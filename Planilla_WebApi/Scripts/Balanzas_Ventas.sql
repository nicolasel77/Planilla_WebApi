/*
    Ventas de las balanzas (El Plateado / Balanza26) copiadas a dbDatos para mostrarlas en Sistema-Web › Franquicia.

    Origen:  dbBalanza en 100.115.164.56 (servidor de El Plateado). Tabla dbo.Ventas: una fila por lectura
             confirmada de una balanza (sucursal, balanza, PLU, fecha, turno, importe, kg, cantidad).
             Allá las ventas solo se agregan; lo único que se borra son las cargadas a mano (Manual = 1).
    Destino: dbDatos en 192.168.1.11 (este script se corre acá, en dbDatos).

    Qué hace:
      1. Tablas Balanzas_* con la copia (ventas, sucursales, balanzas, productos, turnos, PLU genéricos).
      2. Balanzas_Sucursales.Id_Sucursal: a qué sucursal de dbDatos corresponde cada sucursal de dbBalanza.
         Se completa A MANO una vez (ver el final). La copia nunca lo pisa.
      3. dbo.sp_Balanzas_Copiar: trae lo nuevo por servidor vinculado. Se puede correr las veces que haga falta:
         trae las ventas con IdVenta nuevo y vuelve a revisar los últimos @DiasRevisar días (agrega lo que falte
         y saca lo que allá se borró). Para rehacer todo: EXEC dbo.sp_Balanzas_Copiar @DiasRevisar = 3650.
      4. dbo.vw_Balanzas_Ventas y dbo.sp_Balanzas_Resumen (lo usa la API: api/Balanzas/Resumen).

    Se puede correr más de una vez. Anda en SQL Server 2012 o más nuevo.

    ANTES de correrlo, una sola vez:
      a) En 100.115.164.56 (dbBalanza), un usuario para Sistema-Web: lee las tablas para la copia y ejecuta los
         procedimientos spWeb* del panel de balanzas (rol SistemaWeb, lo crea Balanza26/Oficina/sql/036_pedidos_web.sql,
         que ya viene en actualizar-base.sql):
             CREATE LOGIN sistemaweb_dbdatos WITH PASSWORD = '<clave>';
             USE dbBalanza; CREATE USER sistemaweb_dbdatos FOR LOGIN sistemaweb_dbdatos;
             ALTER ROLE db_datareader ADD MEMBER sistemaweb_dbdatos;
             ALTER ROLE SistemaWeb ADD MEMBER sistemaweb_dbdatos;
      b) En 192.168.1.11, el servidor vinculado BALANZAS (cambiar <clave>):
             EXEC sp_addlinkedserver @server = N'BALANZAS', @srvproduct = N'', @provider = N'SQLNCLI11',
                                     @datasrc = N'100.115.164.56';
             EXEC sp_addlinkedsrvlogin @rmtsrvname = N'BALANZAS', @useself = N'False',
                                       @rmtuser = N'sistemaweb_dbdatos', @rmtpassword = N'<clave>';
             EXEC sp_serveroption N'BALANZAS', N'rpc out', N'true';   -- para el panel de balanzas (spWeb*)
             -- Si SQLNCLI11 no está instalado, usar @provider = N'MSOLEDBSQL'.
             -- Probar: SELECT TOP 5 * FROM BALANZAS.dbBalanza.dbo.Ventas ORDER BY IdVenta DESC;
      c) Programar la copia cada 15 minutos (ver el final del script).
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* ------------------------------------------------------------------
   1. Tablas de la copia
   ------------------------------------------------------------------ */
IF OBJECT_ID('dbo.Balanzas_Sucursales') IS NULL
    CREATE TABLE dbo.Balanzas_Sucursales (
        Id_Sucursal_Balanza int           NOT NULL CONSTRAINT PK_Balanzas_Sucursales PRIMARY KEY,  -- id en dbBalanza
        Nombre              nvarchar(100) NOT NULL,
        Id_Sucursal         int           NULL      -- sucursal de dbDatos; se completa a mano
    );
GO

IF OBJECT_ID('dbo.Balanzas_Balanzas') IS NULL
    CREATE TABLE dbo.Balanzas_Balanzas (
        IdBalanza           int           NOT NULL CONSTRAINT PK_Balanzas_Balanzas PRIMARY KEY,
        Id_Sucursal_Balanza int           NOT NULL,
        Nombre              nvarchar(100) NOT NULL
    );
GO

IF OBJECT_ID('dbo.Balanzas_Productos') IS NULL
    CREATE TABLE dbo.Balanzas_Productos (
        IdProducto int           NOT NULL CONSTRAINT PK_Balanzas_Productos PRIMARY KEY,           -- id en dbBalanza
        PLU        int           NOT NULL,
        Nombre     nvarchar(100) NOT NULL,
        Pesable    bit           NOT NULL
    );
GO

IF OBJECT_ID('dbo.Balanzas_Turnos') IS NULL
    CREATE TABLE dbo.Balanzas_Turnos (
        Codigo      tinyint      NOT NULL CONSTRAINT PK_Balanzas_Turnos PRIMARY KEY,
        Descripcion nvarchar(50) NOT NULL
    );
GO

IF OBJECT_ID('dbo.Balanzas_PlusGenericos') IS NULL
    CREATE TABLE dbo.Balanzas_PlusGenericos (
        PLU         int           NOT NULL CONSTRAINT PK_Balanzas_PlusGenericos PRIMARY KEY,
        Descripcion nvarchar(100) NOT NULL
    );
GO

IF OBJECT_ID('dbo.Balanzas_Ventas') IS NULL
BEGIN
    CREATE TABLE dbo.Balanzas_Ventas (
        IdVenta             bigint        NOT NULL CONSTRAINT PK_Balanzas_Ventas PRIMARY KEY,   -- mismo IdVenta que en dbBalanza
        Id_Sucursal_Balanza int           NOT NULL,
        IdBalanza           int           NOT NULL,
        PLU                 int           NOT NULL,
        IdProducto          int           NULL,      -- NULL: PLU 0 o PLU que no estaba en productos
        Fecha               date          NOT NULL,
        Horario             tinyint       NOT NULL,
        Cantidad            bigint        NOT NULL,  -- cantidad de ventas (tickets/etiquetas)
        Importe             decimal(14,2) NOT NULL,  -- Importe + ImportePre de dbBalanza
        Kg                  decimal(14,3) NOT NULL,
        Unidades            bigint        NOT NULL,  -- PesoUnidadesCrudo + PesoUnidadesPreCrudo (unidades si no es pesable)
        Manual              bit           NOT NULL,
        Copiada             datetime2(0)  NOT NULL CONSTRAINT DF_Balanzas_Ventas_Copiada DEFAULT (SYSDATETIME())
    );
    CREATE INDEX IX_Balanzas_Ventas_Fecha ON dbo.Balanzas_Ventas (Fecha, Id_Sucursal_Balanza)
        INCLUDE (IdBalanza, PLU, IdProducto, Horario, Cantidad, Importe, Kg, Unidades);
END;
GO

-- Registro de cada copia (para ver en la web cuándo se copió por última vez y si falló).
IF OBJECT_ID('dbo.Balanzas_Copias') IS NULL
    CREATE TABLE dbo.Balanzas_Copias (
        Id        int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Balanzas_Copias PRIMARY KEY,
        Inicio    datetime2(0)  NOT NULL,
        Fin       datetime2(0)  NULL,
        Nuevas    int           NULL,
        Borradas  int           NULL,
        Ok        bit           NOT NULL CONSTRAINT DF_Balanzas_Copias_Ok DEFAULT (0),
        Error     nvarchar(2000) NULL
    );
GO

/* ------------------------------------------------------------------
   2. Copia desde dbBalanza
   ------------------------------------------------------------------ */
IF OBJECT_ID('dbo.sp_Balanzas_Copiar') IS NULL
    EXEC ('CREATE PROCEDURE dbo.sp_Balanzas_Copiar AS RETURN 0;');
GO
ALTER PROCEDURE dbo.sp_Balanzas_Copiar
    @Servidor    sysname = N'BALANZAS',   -- servidor vinculado que apunta a 100.115.164.56
    @Base        sysname = N'dbBalanza',
    @DiasRevisar int     = 7              -- días hacia atrás que se vuelven a comparar completos
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Una copia por vez (si el job se superpone con una corrida a mano, la segunda no hace nada).
    DECLARE @lock int;
    EXEC @lock = sp_getapplock @Resource = N'sp_Balanzas_Copiar', @LockMode = N'Exclusive',
                               @LockOwner = N'Session', @LockTimeout = 0;
    IF @lock < 0
    BEGIN
        PRINT 'Ya hay una copia corriendo.';
        RETURN 0;
    END;

    DECLARE @IdCopia int, @Nuevas int = 0, @Borradas int = 0;
    INSERT INTO dbo.Balanzas_Copias (Inicio) VALUES (SYSDATETIME());
    SET @IdCopia = SCOPE_IDENTITY();

    BEGIN TRY
        DECLARE @r nvarchar(400) = QUOTENAME(@Servidor) + N'.' + QUOTENAME(@Base) + N'.dbo.';
        DECLARE @sql nvarchar(max);
        DECLARE @Max bigint = ISNULL((SELECT MAX(IdVenta) FROM dbo.Balanzas_Ventas), 0);
        DECLARE @Desde date = DATEADD(day, -ABS(@DiasRevisar), CAST(GETDATE() AS date));

        /* 2.1 Tablas chicas: se traen completas */
        CREATE TABLE #suc (Id int NOT NULL PRIMARY KEY, Nombre nvarchar(100) NOT NULL);
        CREATE TABLE #bal (IdBalanza int NOT NULL PRIMARY KEY, IdSucursal int NOT NULL, Nombre nvarchar(100) NOT NULL);
        CREATE TABLE #prod (IdProducto int NOT NULL PRIMARY KEY, PLU int NOT NULL, Nombre nvarchar(100) NOT NULL, Pesable bit NOT NULL);
        CREATE TABLE #tur (Codigo tinyint NOT NULL PRIMARY KEY, Descripcion nvarchar(50) NOT NULL);
        CREATE TABLE #gen (PLU int NOT NULL PRIMARY KEY, Descripcion nvarchar(100) NOT NULL);

        SET @sql = N'INSERT INTO #suc SELECT IdSucursal, Nombre FROM ' + @r + N'vwSucursales;
                     INSERT INTO #bal SELECT IdBalanza, IdSucursal, Nombre FROM ' + @r + N'vwBalanzas;
                     INSERT INTO #prod SELECT IdProducto, PLU, Nombre, Pesable FROM ' + @r + N'vwProductosPlu;
                     INSERT INTO #tur SELECT Codigo, Descripcion FROM ' + @r + N'RangosHorarios;
                     INSERT INTO #gen SELECT PLU, Descripcion FROM ' + @r + N'PlusGenericos;';
        EXEC sp_executesql @sql;

        /* 2.2 Ventas: las nuevas (IdVenta > el último copiado) y todas las de los últimos días */
        CREATE TABLE #ven (
            IdVenta bigint NOT NULL PRIMARY KEY, IdSucursal int NOT NULL, IdBalanza int NOT NULL, PLU int NOT NULL,
            IdProducto int NULL, Fecha date NOT NULL, Horario tinyint NOT NULL, Cantidad bigint NOT NULL,
            Importe decimal(14,2) NOT NULL, Kg decimal(14,3) NOT NULL, Unidades bigint NOT NULL, Manual bit NOT NULL
        );
        SET @sql = N'INSERT INTO #ven
                     SELECT IdVenta, IdSucursal, IdBalanza, PLU, IdProducto, Fecha, Horario, Cantidad,
                            Importe + ImportePre, Kg, PesoUnidadesCrudo + PesoUnidadesPreCrudo, ISNULL(Manual, 0)
                     FROM ' + @r + N'Ventas
                     WHERE IdVenta > @Max OR Fecha >= @Desde;';
        EXEC sp_executesql @sql, N'@Max bigint, @Desde date', @Max = @Max, @Desde = @Desde;

        /* 2.3 Guardar todo junto */
        BEGIN TRAN;

        -- Sucursales: se actualiza el nombre; Id_Sucursal (la equivalencia con dbDatos) no se toca.
        UPDATE d SET Nombre = s.Nombre
        FROM dbo.Balanzas_Sucursales d JOIN #suc s ON s.Id = d.Id_Sucursal_Balanza
        WHERE d.Nombre <> s.Nombre;
        INSERT INTO dbo.Balanzas_Sucursales (Id_Sucursal_Balanza, Nombre)
        SELECT s.Id, s.Nombre FROM #suc s
        WHERE NOT EXISTS (SELECT 1 FROM dbo.Balanzas_Sucursales d WHERE d.Id_Sucursal_Balanza = s.Id);

        DELETE FROM dbo.Balanzas_Balanzas;
        INSERT INTO dbo.Balanzas_Balanzas (IdBalanza, Id_Sucursal_Balanza, Nombre) SELECT IdBalanza, IdSucursal, Nombre FROM #bal;
        DELETE FROM dbo.Balanzas_Productos;
        INSERT INTO dbo.Balanzas_Productos (IdProducto, PLU, Nombre, Pesable) SELECT IdProducto, PLU, Nombre, Pesable FROM #prod;
        DELETE FROM dbo.Balanzas_Turnos;
        INSERT INTO dbo.Balanzas_Turnos (Codigo, Descripcion) SELECT Codigo, Descripcion FROM #tur;
        DELETE FROM dbo.Balanzas_PlusGenericos;
        INSERT INTO dbo.Balanzas_PlusGenericos (PLU, Descripcion) SELECT PLU, Descripcion FROM #gen;

        -- Las que allá ya no están (ventas a mano borradas) dentro de los días revisados.
        DELETE d FROM dbo.Balanzas_Ventas d
        WHERE d.Fecha >= @Desde AND NOT EXISTS (SELECT 1 FROM #ven v WHERE v.IdVenta = d.IdVenta);
        SET @Borradas = @@ROWCOUNT;

        INSERT INTO dbo.Balanzas_Ventas (IdVenta, Id_Sucursal_Balanza, IdBalanza, PLU, IdProducto, Fecha, Horario,
                                         Cantidad, Importe, Kg, Unidades, Manual)
        SELECT v.IdVenta, v.IdSucursal, v.IdBalanza, v.PLU, v.IdProducto, v.Fecha, v.Horario,
               v.Cantidad, v.Importe, v.Kg, v.Unidades, v.Manual
        FROM #ven v
        WHERE NOT EXISTS (SELECT 1 FROM dbo.Balanzas_Ventas d WHERE d.IdVenta = v.IdVenta);
        SET @Nuevas = @@ROWCOUNT;

        COMMIT;

        UPDATE dbo.Balanzas_Copias SET Fin = SYSDATETIME(), Nuevas = @Nuevas, Borradas = @Borradas, Ok = 1 WHERE Id = @IdCopia;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        UPDATE dbo.Balanzas_Copias SET Fin = SYSDATETIME(), Ok = 0, Error = LEFT(ERROR_MESSAGE(), 2000) WHERE Id = @IdCopia;
        EXEC sp_releaseapplock @Resource = N'sp_Balanzas_Copiar', @LockOwner = N'Session';
        THROW;
    END CATCH;

    EXEC sp_releaseapplock @Resource = N'sp_Balanzas_Copiar', @LockOwner = N'Session';

    -- Se guardan los últimos 90 días de registro de copias.
    DELETE FROM dbo.Balanzas_Copias WHERE Inicio < DATEADD(day, -90, SYSDATETIME());

    SELECT @Nuevas AS Nuevas, @Borradas AS Borradas;
END;
GO

/* ------------------------------------------------------------------
   3. Vista con nombres y sucursal de dbDatos
   ------------------------------------------------------------------ */
IF OBJECT_ID('dbo.vw_Balanzas_Ventas') IS NULL
    EXEC ('CREATE VIEW dbo.vw_Balanzas_Ventas AS SELECT 1 AS x;');
GO
ALTER VIEW dbo.vw_Balanzas_Ventas AS
SELECT v.IdVenta, v.Fecha, v.Horario,
       ISNULL(t.Descripcion, N'Horario ' + CAST(v.Horario AS nvarchar(3))) AS Turno,
       s.Id_Sucursal,                         -- sucursal de dbDatos (NULL si falta la equivalencia)
       v.Id_Sucursal_Balanza, s.Nombre AS Sucursal_Balanza,
       v.IdBalanza, ISNULL(b.Nombre, N'Balanza ' + CAST(v.IdBalanza AS nvarchar(10))) AS Balanza,
       v.PLU, v.IdProducto,
       COALESCE(p.Nombre, g.Descripcion,
                CASE WHEN v.PLU = 0 THEN N'(sin PLU)' ELSE N'(PLU ' + CAST(v.PLU AS nvarchar(10)) + N' sin producto)' END) AS Producto,
       v.Cantidad, v.Importe,
       CASE WHEN ISNULL(p.Pesable, 1) = 1 THEN v.Kg ELSE 0 END AS Kg,
       CASE WHEN p.Pesable = 0 THEN v.Unidades ELSE 0 END AS Unidades,
       CAST(CASE WHEN v.PLU = 0 OR g.PLU IS NOT NULL OR v.IdProducto IS NULL THEN 1 ELSE 0 END AS bit) AS SinProducto,
       v.Manual
FROM dbo.Balanzas_Ventas v
LEFT JOIN dbo.Balanzas_Sucursales s ON s.Id_Sucursal_Balanza = v.Id_Sucursal_Balanza
LEFT JOIN dbo.Balanzas_Balanzas b ON b.IdBalanza = v.IdBalanza
LEFT JOIN dbo.Balanzas_Productos p ON p.IdProducto = v.IdProducto
LEFT JOIN dbo.Balanzas_PlusGenericos g ON g.PLU = v.PLU
LEFT JOIN dbo.Balanzas_Turnos t ON t.Codigo = v.Horario;
GO

/* ------------------------------------------------------------------
   4. Resumen para la web (api/Balanzas/Resumen)
      @Sucursal = sucursal de dbDatos; 0 = todas las que tienen balanzas.
      Período anterior: hasta 7 días, los mismos días de la semana anterior (lunes a viernes contra lunes a
      viernes); más largo, las mismas fechas del mes anterior (mes completo contra mes completo).
      Devuelve 6 resultados, en este orden:
        1) totales del período y del anterior   2) por día (con el mismo día de la semana anterior)
        3) por balanza   4) por turno   5) productos (ranking)   6) estado de la copia
   ------------------------------------------------------------------ */
IF OBJECT_ID('dbo.sp_Balanzas_Resumen') IS NULL
    EXEC ('CREATE PROCEDURE dbo.sp_Balanzas_Resumen AS RETURN 0;');
GO
ALTER PROCEDURE dbo.sp_Balanzas_Resumen
    @Desde date, @Hasta date, @Sucursal int = 0
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @dias int = DATEDIFF(day, @Desde, @Hasta) + 1;
    DECLARE @antDesde date, @antHasta date;
    IF @dias <= 7
        SELECT @antDesde = DATEADD(day, -7, @Desde), @antHasta = DATEADD(day, -7, @Hasta);
    ELSE
        SELECT @antDesde = DATEADD(month, -1, @Desde),
               @antHasta = CASE WHEN @Hasta = EOMONTH(@Hasta) THEN EOMONTH(DATEADD(month, -1, @Hasta))
                                ELSE DATEADD(month, -1, @Hasta) END;
    DECLARE @minDesde date = CASE WHEN @antDesde < DATEADD(day, -7, @Desde) THEN @antDesde ELSE DATEADD(day, -7, @Desde) END;

    SELECT Fecha, Turno, Horario, Balanza, IdBalanza, PLU, Producto, Cantidad, Importe, Kg, Unidades, SinProducto
    INTO #v
    FROM dbo.vw_Balanzas_Ventas
    WHERE Fecha BETWEEN @minDesde AND @Hasta
      AND (@Sucursal = 0 OR Id_Sucursal = @Sucursal);

    -- 1) Totales
    SELECT
        ISNULL(SUM(CASE WHEN Fecha >= @Desde THEN Importe END), 0)  AS Importe,
        ISNULL(SUM(CASE WHEN Fecha >= @Desde THEN Kg END), 0)       AS Kg,
        ISNULL(SUM(CASE WHEN Fecha >= @Desde THEN Unidades END), 0) AS Unidades,
        ISNULL(SUM(CASE WHEN Fecha >= @Desde THEN Cantidad END), 0) AS Ventas,
        ISNULL(SUM(CASE WHEN Fecha >= @Desde AND SinProducto = 1 THEN Importe END), 0) AS ImporteSinProducto,
        ISNULL(SUM(CASE WHEN Fecha BETWEEN @antDesde AND @antHasta THEN Importe END), 0)  AS ImporteAnterior,
        ISNULL(SUM(CASE WHEN Fecha BETWEEN @antDesde AND @antHasta THEN Kg END), 0)       AS KgAnterior,
        ISNULL(SUM(CASE WHEN Fecha BETWEEN @antDesde AND @antHasta THEN Cantidad END), 0) AS VentasAnterior,
        @antDesde AS DesdeAnterior, @antHasta AS HastaAnterior
    FROM #v;

    -- 2) Por día, con el mismo día de la semana anterior
    ;WITH d AS (
        SELECT Fecha, SUM(Importe) AS Importe, SUM(Kg) AS Kg, SUM(Cantidad) AS Ventas FROM #v GROUP BY Fecha
    ), f AS (
        SELECT @Desde AS Fecha
        UNION ALL
        SELECT DATEADD(day, 1, Fecha) FROM f WHERE Fecha < @Hasta
    )
    SELECT f.Fecha, ISNULL(d.Importe, 0) AS Importe, ISNULL(d.Kg, 0) AS Kg, ISNULL(d.Ventas, 0) AS Ventas,
           a.Importe AS ImporteSemanaAnterior
    FROM f
    LEFT JOIN d ON d.Fecha = f.Fecha
    LEFT JOIN d a ON a.Fecha = DATEADD(day, -7, f.Fecha)
    ORDER BY f.Fecha
    OPTION (MAXRECURSION 400);

    -- 3) Por balanza
    SELECT IdBalanza, Balanza, SUM(Importe) AS Importe, SUM(Kg) AS Kg, SUM(Cantidad) AS Ventas
    FROM #v WHERE Fecha >= @Desde
    GROUP BY IdBalanza, Balanza
    ORDER BY SUM(Importe) DESC;

    -- 4) Por turno
    SELECT Horario, Turno, SUM(Importe) AS Importe, SUM(Kg) AS Kg, SUM(Cantidad) AS Ventas
    FROM #v WHERE Fecha >= @Desde
    GROUP BY Horario, Turno
    ORDER BY Horario;

    -- 5) Productos, con el período anterior
    ;WITH act AS (
        SELECT PLU, Producto, SinProducto, SUM(Importe) AS Importe, SUM(Kg) AS Kg, SUM(Unidades) AS Unidades, SUM(Cantidad) AS Ventas
        FROM #v WHERE Fecha >= @Desde
        GROUP BY PLU, Producto, SinProducto
    ), ant AS (
        SELECT PLU, SUM(Importe) AS Importe FROM #v WHERE Fecha BETWEEN @antDesde AND @antHasta GROUP BY PLU
    )
    SELECT act.PLU, act.Producto, act.SinProducto, act.Importe, act.Kg, act.Unidades, act.Ventas,
           ant.Importe AS ImporteAnterior
    FROM act LEFT JOIN ant ON ant.PLU = act.PLU
    ORDER BY act.Importe DESC;

    -- 6) Estado de la copia: última copia buena, último error y última fecha con ventas
    SELECT
        (SELECT MAX(Fin) FROM dbo.Balanzas_Copias WHERE Ok = 1) AS UltimaCopia,
        (SELECT TOP 1 Error FROM dbo.Balanzas_Copias c WHERE Ok = 0 AND Fin IS NOT NULL
            AND Inicio > ISNULL((SELECT MAX(Inicio) FROM dbo.Balanzas_Copias WHERE Ok = 1), '19000101')
         ORDER BY Inicio DESC) AS ErrorCopia,
        (SELECT MAX(v.Fecha) FROM dbo.vw_Balanzas_Ventas v WHERE @Sucursal = 0 OR v.Id_Sucursal = @Sucursal) AS UltimaVenta;
END;
GO

/* ------------------------------------------------------------------
   5. Equivalencia de sucursales (a mano, una vez)
      Después de la primera copia, ver las sucursales de dbBalanza:
          SELECT * FROM dbo.Balanzas_Sucursales;
      y poner el número de sucursal de dbDatos (el mismo que usa Sistema-Web), por ejemplo:
          UPDATE dbo.Balanzas_Sucursales SET Id_Sucursal = 25 WHERE Id_Sucursal_Balanza = 1;
      Las que queden en NULL solo se ven eligiendo "Todas" desde la oficina.

   6. Programar la copia cada 15 minutos
      Con SQL Server Agent (no existe en la edición Express):
          EXEC msdb.dbo.sp_add_job @job_name = N'Copiar ventas de balanzas';
          EXEC msdb.dbo.sp_add_jobstep @job_name = N'Copiar ventas de balanzas', @step_name = N'Copiar',
               @subsystem = N'TSQL', @database_name = N'dbDatos', @command = N'EXEC dbo.sp_Balanzas_Copiar;';
          EXEC msdb.dbo.sp_add_schedule @schedule_name = N'Cada 15 minutos', @freq_type = 4, @freq_interval = 1,
               @freq_subday_type = 4, @freq_subday_interval = 15;
          EXEC msdb.dbo.sp_attach_schedule @job_name = N'Copiar ventas de balanzas', @schedule_name = N'Cada 15 minutos';
          EXEC msdb.dbo.sp_add_jobserver @job_name = N'Copiar ventas de balanzas';
      Con SQL Express, una tarea del Programador de tareas de Windows en 192.168.1.11 (cmd como administrador):
          schtasks /Create /TN "Copiar ventas de balanzas" /SC MINUTE /MO 15 /RU SYSTEM ^
                   /TR "sqlcmd -S localhost -E -d dbDatos -Q \"EXEC dbo.sp_Balanzas_Copiar\""
          (SYSTEM tiene que tener permiso en dbDatos; si no, usar -U y -P con un usuario de SQL.)

   Primera copia completa, a mano:
          EXEC dbo.sp_Balanzas_Copiar @DiasRevisar = 3650;
   ------------------------------------------------------------------ */
