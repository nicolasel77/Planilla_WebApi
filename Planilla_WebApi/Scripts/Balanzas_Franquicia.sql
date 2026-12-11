/*
    Base de balanzas de la franquicia (Sistema-Web), en 192.168.1.11.

    La franquicia es otra empresa que El Plateado: tiene su propia base de balanzas, con las mismas tablas y
    procedimientos de Balanza26, pero con las sucursales de dbDatos (1 Los Alamos, etc.). La API la usa directo
    (misma instancia que dbDatos): no hay copia ni servidor vinculado.

    Pasos, una sola vez:
      1. Crear la base y sus tablas con el script de Balanza26 (repo Balanza26, sql/crear-base.sql):
             CREATE DATABASE dbBalanzaFranquicia;
             sqlcmd -S 192.168.1.11 -d dbBalanzaFranquicia -E -I -i crear-base.sql
         (para actualizarla más adelante: sql/actualizar-base.sql, igual que la de El Plateado).
      2. Elegir arriba la base dbBalanzaFranquicia y correr ESTE script (F5). Copia las sucursales de dbDatos con
         el mismo número y le da a la API permiso para ejecutar los procedimientos spWeb* (rol SistemaWeb).
         Cambiar @UsuarioApi por el usuario de SQL de la cadena DefaultConnection de la API (el "User Id" del
         appsettings.json, por ejemplo Nikorasu; NO el usuario con el que se entra a la web).
      3. En appsettings.json de la API:  "Reglas": { "Balanzas": { "Base": "dbBalanzaFranquicia", ... } }
      4. En cada sucursal con balanzas: el lector de Balanza26 (LectorBalanzas) apuntando a dbBalanzaFranquicia,
         y las balanzas cargadas (Sistema-Web › Administrar balanzas › Balanzas, o Balanza26).
      5. Para que "Guardar y enviar" llegue a las balanzas: una instancia del servicio de la oficina de Balanza26
         (OficinaWeb) con ConnectionStrings:dbBalanza apuntando a dbBalanzaFranquicia. Es la que arma los envíos
         que pide la web (Servicios/PedidosWeb.cs).

    Anda desde SQL Server 2012 (no usa CREATE OR ALTER).
    Se puede correr más de una vez (vuelve a copiar nombres y sucursales nuevas). Sucursales con Ver = 0 en
    dbDatos quedan ocultas.

    Productos y rubros: salen de dbDatos.dbo.Productos y dbDatos.dbo.TipoProductos (se cargan en Programa1).
    La API los lee de dbDatos y los pasa a dbo.spWebSincronizarProductos (creado acá) antes de mostrar productos o
    precios y antes de cada envío. Mismo número: id_producto = Productos.Id, PLU (Alias) = Productos.Id,
    id_tipo = Id_Tipo; Ver, Pesable y Multiplicador iguales. Nunca borra productos (se perderían ventas): uno que
    ya no está en dbDatos queda oculto.

    Precios: son los de franquicia de dbDatos (dbo.f_Precio_fr, tabla Precios_Franquicia, se cargan en Programa1);
    el franquiciado no los cambia. La API los pasa a dbo.spWebSincronizarPrecios (creado acá) antes de mostrarlos
    y antes de cada envío: si el precio de hoy cambió, se guarda con fecha de hoy en la base de balanzas.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @UsuarioApi sysname = N'<usuario de la API>';

IF DB_NAME() IN (N'master', N'dbDatos') OR OBJECT_ID('dbo.sucursales') IS NULL OR OBJECT_ID('dbo.spWebSucursales') IS NULL
BEGIN
    RAISERROR(N'Elegí la base de balanzas de la franquicia (creada con crear-base.sql de Balanza26) antes de correr esto.', 16, 1);
    RETURN;
END;

BEGIN TRAN;

-- Sucursales con el mismo número que en dbDatos
SET IDENTITY_INSERT dbo.sucursales ON;
INSERT INTO dbo.sucursales (id_sucursal, nombre_sucursal, ver)
SELECT s.Id, LEFT(s.Nombre, 100), ISNULL(s.Ver, 1)
FROM dbDatos.dbo.Sucursales s
WHERE NOT EXISTS (SELECT 1 FROM dbo.sucursales b WHERE b.id_sucursal = s.Id);
SET IDENTITY_INSERT dbo.sucursales OFF;

UPDATE b SET nombre_sucursal = LEFT(s.Nombre, 100), ver = ISNULL(s.Ver, 1)
FROM dbo.sucursales b
JOIN dbDatos.dbo.Sucursales s ON s.Id = b.id_sucursal
WHERE ISNULL(b.nombre_sucursal, '') <> LEFT(s.Nombre, 100) OR b.ver <> ISNULL(s.Ver, 1);

COMMIT;

-- Permiso para la API: sólo ejecutar los spWeb* (no lee ni cambia tablas directo)
IF @UsuarioApi <> N'<usuario de la API>' AND SUSER_ID(@UsuarioApi) IS NULL
    PRINT N'No existe el usuario de SQL "' + @UsuarioApi + N'" en este servidor. Poné en @UsuarioApi el User Id de la cadena DefaultConnection de la API (no el usuario de la web).';
ELSE IF @UsuarioApi <> N'<usuario de la API>'
BEGIN
    DECLARE @sql nvarchar(400);
    IF DATABASE_PRINCIPAL_ID(@UsuarioApi) IS NULL
    BEGIN
        SET @sql = N'CREATE USER ' + QUOTENAME(@UsuarioApi) + N' FOR LOGIN ' + QUOTENAME(@UsuarioApi) + N';';
        EXEC (@sql);
    END;
    SET @sql = N'ALTER ROLE SistemaWeb ADD MEMBER ' + QUOTENAME(@UsuarioApi) + N';';
    EXEC (@sql);
END
ELSE
    PRINT N'Falta poner @UsuarioApi: la API no va a poder usar la base hasta darle el rol SistemaWeb.';

SELECT id_sucursal AS Id, nombre_sucursal AS Nombre, ver AS Ver FROM dbo.sucursales ORDER BY id_sucursal;

/* ------------------------------------------------------------------
   Productos y rubros desde dbDatos (los manda la API en XML):
     <d><t id="1" n="Vacuno"/>...<p id="101" n="Asado" v="1" t="1" s="1" m="1"/>...</d>
   EXECUTE AS OWNER: el usuario de la API sólo tiene EXECUTE y hace falta IDENTITY_INSERT.
   ------------------------------------------------------------------ */
GO
IF OBJECT_ID('dbo.spWebSincronizarProductos') IS NULL
    EXEC ('CREATE PROCEDURE dbo.spWebSincronizarProductos AS RETURN 0;');
GO
ALTER PROCEDURE dbo.spWebSincronizarProductos
    @Datos xml
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @t TABLE (Id int PRIMARY KEY, Nombre varchar(50));
    INSERT INTO @t
    SELECT x.value('@id', 'int'), LEFT(x.value('@n', 'nvarchar(200)'), 50)
    FROM @Datos.nodes('/d/t') a(x);

    DECLARE @p TABLE (Id int PRIMARY KEY, Nombre varchar(100), Ver bit, IdTipo int NULL, Pesable bit, Mult float);
    INSERT INTO @p
    SELECT x.value('@id', 'int'), LEFT(x.value('@n', 'nvarchar(200)'), 100), x.value('@v', 'bit'),
           NULLIF(x.value('@t', 'int'), 0), x.value('@s', 'bit'), ISNULL(NULLIF(x.value('@m', 'float'), 0), 1)
    FROM @Datos.nodes('/d/p') a(x);

    IF NOT EXISTS (SELECT 1 FROM @p)
    BEGIN
        SELECT CAST(N'No llegó ningún producto de dbDatos: no se cambió nada.' AS nvarchar(300)) AS Problema, 0 AS Id;
        RETURN;
    END;

    -- Un rubro que no está en TipoProductos no se puede usar (clave foránea)
    UPDATE p SET IdTipo = NULL FROM @p p WHERE p.IdTipo IS NOT NULL AND NOT EXISTS (SELECT 1 FROM @t t WHERE t.Id = p.IdTipo);

    -- PLU = Id. Si ese PLU lo usa otro producto que no viene de dbDatos, o es un PLU genérico, no se le pone PLU.
    DECLARE @sinPlu int = (SELECT COUNT(*) FROM @p p
        WHERE EXISTS (SELECT 1 FROM dbo.productos o WHERE o.Alias = p.Id AND o.id_producto <> p.Id
                                                    AND NOT EXISTS (SELECT 1 FROM @p q WHERE q.Id = o.id_producto))
           OR EXISTS (SELECT 1 FROM dbo.PlusGenericos g WHERE g.PLU = p.Id)
           OR p.Id NOT BETWEEN 1 AND 99999);

    BEGIN TRAN;

    SET IDENTITY_INSERT dbo.tipo_producto ON;
    INSERT INTO dbo.tipo_producto (id_tipo_producto, nombre_tipo)
    SELECT t.Id, t.Nombre FROM @t t WHERE NOT EXISTS (SELECT 1 FROM dbo.tipo_producto x WHERE x.id_tipo_producto = t.Id);
    SET IDENTITY_INSERT dbo.tipo_producto OFF;
    UPDATE x SET nombre_tipo = t.Nombre FROM dbo.tipo_producto x JOIN @t t ON t.Id = x.id_tipo_producto
    WHERE ISNULL(x.nombre_tipo, '') COLLATE Latin1_General_BIN <> ISNULL(t.Nombre, '') COLLATE Latin1_General_BIN;

    -- Primero se sacan los PLU que van a cambiar, para que el control de PLU repetido no salte a mitad de camino
    UPDATE o SET Alias = 0
    FROM dbo.productos o
    WHERE o.Alias <> 0 AND EXISTS (SELECT 1 FROM @p p WHERE p.Id = o.Alias AND p.Id <> o.id_producto)
      AND EXISTS (SELECT 1 FROM @p q WHERE q.Id = o.id_producto);

    UPDATE x SET nombre_producto = p.Nombre, ver = p.Ver, id_tipo = p.IdTipo, pesable = p.Pesable, multiplicador = p.Mult
    FROM dbo.productos x JOIN @p p ON p.Id = x.id_producto
    WHERE ISNULL(x.nombre_producto, '') COLLATE Latin1_General_BIN <> ISNULL(p.Nombre, '') COLLATE Latin1_General_BIN OR ISNULL(x.ver, 0) <> p.Ver
       OR ISNULL(x.id_tipo, -1) <> ISNULL(p.IdTipo, -1) OR ISNULL(x.pesable, 0) <> p.Pesable
       OR ISNULL(x.multiplicador, 0) <> p.Mult;

    SET IDENTITY_INSERT dbo.productos ON;
    INSERT INTO dbo.productos (id_producto, nombre_producto, pesable, ver, multiplicador, id_tipo, Alias)
    SELECT p.Id, p.Nombre, p.Pesable, p.Ver, p.Mult, p.IdTipo, 0
    FROM @p p WHERE NOT EXISTS (SELECT 1 FROM dbo.productos x WHERE x.id_producto = p.Id);
    SET IDENTITY_INSERT dbo.productos OFF;

    UPDATE x SET Alias = p.Id
    FROM dbo.productos x JOIN @p p ON p.Id = x.id_producto
    WHERE ISNULL(x.Alias, 0) <> p.Id
      AND p.Id BETWEEN 1 AND 99999
      AND NOT EXISTS (SELECT 1 FROM dbo.PlusGenericos g WHERE g.PLU = p.Id)
      AND NOT EXISTS (SELECT 1 FROM dbo.productos o WHERE o.Alias = p.Id AND o.id_producto <> x.id_producto);

    -- Los que ya no están en dbDatos no se borran (tienen ventas): quedan ocultos
    UPDATE x SET ver = 0
    FROM dbo.productos x
    WHERE ISNULL(x.ver, 0) = 1 AND NOT EXISTS (SELECT 1 FROM @p p WHERE p.Id = x.id_producto);

    COMMIT;

    SELECT CASE WHEN @sinPlu > 0 THEN CAST(@sinPlu AS nvarchar(10)) + N' productos quedaron sin PLU porque su número ya lo usa otro o es un PLU genérico.' END AS Problema,
           (SELECT COUNT(*) FROM @p) AS Id;
END;
GO
GRANT EXECUTE ON dbo.spWebSincronizarProductos TO SistemaWeb;
GO


/* ------------------------------------------------------------------
   Precios de franquicia desde dbDatos (los manda la API en XML):
     <d><r s="1" p="101" v="16500.00"/>...</d>     s = sucursal, p = producto, v = precio
   Sólo guarda (con fecha de hoy) los que cambiaron. Precio 0 o vacío = sin precio en dbDatos: no se toca.
   Devuelve (Problema, Id): Id = cantidad de precios que cambiaron.
   ------------------------------------------------------------------ */
IF OBJECT_ID('dbo.spWebSincronizarPrecios') IS NULL
    EXEC ('CREATE PROCEDURE dbo.spWebSincronizarPrecios AS RETURN 0;');
GO
ALTER PROCEDURE dbo.spWebSincronizarPrecios
    @Datos xml
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @hoy date = CAST(GETDATE() AS date);

    DECLARE @r TABLE (Suc int NOT NULL, Prod int NOT NULL, Precio decimal(14,2) NOT NULL, PRIMARY KEY (Suc, Prod));
    INSERT INTO @r
    SELECT DISTINCT x.value('@s', 'int'), x.value('@p', 'int'), x.value('@v', 'decimal(14,2)')
    FROM @Datos.nodes('/d/r') a(x)
    WHERE x.value('@v', 'decimal(14,2)') > 0;

    -- Sólo sucursales y productos que existen en la base de balanzas
    DELETE r FROM @r r
    WHERE NOT EXISTS (SELECT 1 FROM dbo.sucursales s WHERE s.id_sucursal = r.Suc)
       OR NOT EXISTS (SELECT 1 FROM dbo.productos p WHERE p.id_producto = r.Prod);

    -- Los que ya tienen ese mismo precio vigente no se tocan
    DELETE r FROM @r r
    CROSS APPLY (SELECT TOP 1 pr.precio FROM dbo.precios pr
                 WHERE pr.id_sucursal = r.Suc AND pr.id_producto = r.Prod AND pr.fecha <= @hoy AND pr.precio IS NOT NULL
                 ORDER BY pr.fecha DESC, pr.id DESC) u
    WHERE CAST(u.precio AS decimal(14,2)) = r.Precio;

    BEGIN TRAN;
    UPDATE pr SET precio = r.Precio
    FROM dbo.precios pr JOIN @r r ON r.Suc = pr.id_sucursal AND r.Prod = pr.id_producto
    WHERE pr.fecha = @hoy;
    INSERT INTO dbo.precios (fecha, id_sucursal, id_producto, precio)
    SELECT @hoy, r.Suc, r.Prod, r.Precio FROM @r r
    WHERE NOT EXISTS (SELECT 1 FROM dbo.precios pr WHERE pr.fecha = @hoy AND pr.id_sucursal = r.Suc AND pr.id_producto = r.Prod);
    COMMIT;

    SELECT CAST(NULL AS nvarchar(300)) AS Problema, (SELECT COUNT(*) FROM @r) AS Id;
END;
GO
GRANT EXECUTE ON dbo.spWebSincronizarPrecios TO SistemaWeb;
GO
