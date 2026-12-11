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
         Cambiar @UsuarioApi por el usuario de SQL de la cadena DefaultConnection de la API.
      3. En appsettings.json de la API:  "Reglas": { "Balanzas": { "Base": "dbBalanzaFranquicia", ... } }
      4. En cada sucursal con balanzas: el lector de Balanza26 (LectorBalanzas) apuntando a dbBalanzaFranquicia,
         y las balanzas cargadas (Sistema-Web › Administrar balanzas › Balanzas, o Balanza26).
      5. Para que "Guardar y enviar" llegue a las balanzas: una instancia del servicio de la oficina de Balanza26
         (OficinaWeb) con ConnectionStrings:dbBalanza apuntando a dbBalanzaFranquicia. Es la que arma los envíos
         que pide la web (Servicios/PedidosWeb.cs).

    Se puede correr más de una vez (vuelve a copiar nombres y sucursales nuevas). Sucursales con Ver = 0 en
    dbDatos quedan ocultas.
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
IF @UsuarioApi <> N'<usuario de la API>'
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
