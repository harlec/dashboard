-- Revierte migration_inventario_modelos.sql. Los activos conservan su marca y modelo (son texto).
USE red;
GO
DROP TABLE IF EXISTS dbo.InvModelo;
GO
