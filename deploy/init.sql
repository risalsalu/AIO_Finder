:ON ERROR EXIT
USE master;
EXEC sp_configure 'show advanced options', 1;
RECONFIGURE;
EXEC sp_configure 'max server memory (MB)', 512;
RECONFIGURE;
IF DB_ID(N'aio_finder') IS NULL CREATE DATABASE aio_finder;
GO
IF SUSER_ID(N'aio_app') IS NULL
    CREATE LOGIN aio_app WITH PASSWORD = '$(APP_DB_PASSWORD)', CHECK_POLICY = ON;
GO
USE aio_finder;
IF USER_ID(N'aio_app') IS NULL CREATE USER aio_app FOR LOGIN aio_app;
-- Scoped to this application database; required by EF migrations and Hangfire DDL.
ALTER ROLE db_owner ADD MEMBER aio_app;
GO
