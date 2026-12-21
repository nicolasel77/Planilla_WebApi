-- Ubicación de cada sucursal para el mapa de ventas de Sistema-Web (api/Analisis/Ubicaciones).
-- Base: dbDatos. Agrega dos columnas a Sucursales (si no están) y carga las ubicaciones
-- del mapa "Sucursales" de Google My Maps de Nicolas (bajado el 21/12/2026, 35 sucursales).
-- Se puede correr más de una vez. No borra nada.
-- Para corregir o agregar una sucursal: UPDATE dbo.Sucursales SET Latitud = ..., Longitud = ... WHERE Id = ...
-- (en Google Maps, clic derecho sobre el local muestra "latitud, longitud").

IF COL_LENGTH('dbo.Sucursales', 'Latitud') IS NULL
    ALTER TABLE dbo.Sucursales ADD Latitud DECIMAL(9, 6) NULL;
IF COL_LENGTH('dbo.Sucursales', 'Longitud') IS NULL
    ALTER TABLE dbo.Sucursales ADD Longitud DECIMAL(9, 6) NULL;
GO

UPDATE dbo.Sucursales SET Latitud = -34.780657, Longitud = -58.358634 WHERE Id = 1;
UPDATE dbo.Sucursales SET Latitud = -34.812508, Longitud = -58.366033 WHERE Id = 2;
UPDATE dbo.Sucursales SET Latitud = -34.801336, Longitud = -58.364942 WHERE Id = 3;
UPDATE dbo.Sucursales SET Latitud = -34.778090, Longitud = -58.332288 WHERE Id = 5;
UPDATE dbo.Sucursales SET Latitud = -34.775698, Longitud = -58.350371 WHERE Id = 8;
UPDATE dbo.Sucursales SET Latitud = -34.832931, Longitud = -58.385480 WHERE Id = 10;
UPDATE dbo.Sucursales SET Latitud = -34.801685, Longitud = -58.339196 WHERE Id = 11;
UPDATE dbo.Sucursales SET Latitud = -34.803633, Longitud = -58.340062 WHERE Id = 12;
UPDATE dbo.Sucursales SET Latitud = -34.765161, Longitud = -58.358598 WHERE Id = 14;
UPDATE dbo.Sucursales SET Latitud = -34.794513, Longitud = -58.360248 WHERE Id = 15;
UPDATE dbo.Sucursales SET Latitud = -34.723230, Longitud = -58.337734 WHERE Id = 16;
UPDATE dbo.Sucursales SET Latitud = -34.761368, Longitud = -58.361471 WHERE Id = 17;
UPDATE dbo.Sucursales SET Latitud = -34.783161, Longitud = -58.317311 WHERE Id = 19;
UPDATE dbo.Sucursales SET Latitud = -34.830633, Longitud = -58.386817 WHERE Id = 20;
UPDATE dbo.Sucursales SET Latitud = -34.768555, Longitud = -58.356324 WHERE Id = 21;
UPDATE dbo.Sucursales SET Latitud = -34.712335, Longitud = -58.425408 WHERE Id = 22;
UPDATE dbo.Sucursales SET Latitud = -34.768073, Longitud = -58.375112 WHERE Id = 23;
UPDATE dbo.Sucursales SET Latitud = -34.773180, Longitud = -58.312635 WHERE Id = 25;
UPDATE dbo.Sucursales SET Latitud = -34.693039, Longitud = -58.405103 WHERE Id = 26;
UPDATE dbo.Sucursales SET Latitud = -34.674049, Longitud = -58.386536 WHERE Id = 27;
UPDATE dbo.Sucursales SET Latitud = -34.684479, Longitud = -58.386474 WHERE Id = 28;
UPDATE dbo.Sucursales SET Latitud = -34.675901, Longitud = -58.403186 WHERE Id = 29;
UPDATE dbo.Sucursales SET Latitud = -34.872891, Longitud = -58.275782 WHERE Id = 31;
UPDATE dbo.Sucursales SET Latitud = -34.771273, Longitud = -58.296963 WHERE Id = 32;
UPDATE dbo.Sucursales SET Latitud = -34.784305, Longitud = -58.343901 WHERE Id = 33;
UPDATE dbo.Sucursales SET Latitud = -34.842411, Longitud = -58.278690 WHERE Id = 34;
UPDATE dbo.Sucursales SET Latitud = -34.780207, Longitud = -58.336249 WHERE Id = 35;
UPDATE dbo.Sucursales SET Latitud = -34.768291, Longitud = -58.291036 WHERE Id = 36;
UPDATE dbo.Sucursales SET Latitud = -34.806317, Longitud = -58.383771 WHERE Id = 38;
UPDATE dbo.Sucursales SET Latitud = -34.835318, Longitud = -58.278406 WHERE Id = 40;
UPDATE dbo.Sucursales SET Latitud = -34.788735, Longitud = -58.313355 WHERE Id = 47;
UPDATE dbo.Sucursales SET Latitud = -34.774369, Longitud = -58.393688 WHERE Id = 48;
UPDATE dbo.Sucursales SET Latitud = -34.844721, Longitud = -58.284026 WHERE Id = 49;
UPDATE dbo.Sucursales SET Latitud = -34.772986, Longitud = -58.323606 WHERE Id = 502;
UPDATE dbo.Sucursales SET Latitud = -34.785774, Longitud = -58.346353 WHERE Id = 503;
GO

-- Sucursales propias que todavía no tienen ubicación
SELECT Id, Nombre, Direccion FROM dbo.Sucursales WHERE Propio = 1 AND Ver = 1 AND (Latitud IS NULL OR Longitud IS NULL) ORDER BY Id;
