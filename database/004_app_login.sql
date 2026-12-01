-- The application login can read and write data but cannot alter tables or disable the append-only triggers.
-- Run in the FertErp database after creating the server login FertErpApp.
CREATE USER FertErpApp FOR LOGIN FertErpApp;
ALTER ROLE db_datareader ADD MEMBER FertErpApp;
ALTER ROLE db_datawriter ADD MEMBER FertErpApp;
