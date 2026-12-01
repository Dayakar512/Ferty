-- Targets: lose at most 15 minutes of data (log backup every 15 minutes) and restore within 4 hours.
-- 1. One-time setup, in master. Keep the certificate and its private key backup OFF the database server.
--    CREATE MASTER KEY ENCRYPTION BY PASSWORD = '<set a strong password>';
--    CREATE CERTIFICATE FertErpBackupCert WITH SUBJECT = 'FertErp backup encryption';
--    BACKUP CERTIFICATE FertErpBackupCert TO FILE = 'D:\Keys\FertErpBackupCert.cer'
--        WITH PRIVATE KEY (FILE = 'D:\Keys\FertErpBackupCert.pvk', ENCRYPTION BY PASSWORD = '<set another password>');
--    ALTER DATABASE FertErp SET RECOVERY FULL;
-- SQL Server Express cannot create encrypted backups or run SQL Agent jobs: use another edition,
-- or encrypt the files with a separate tool and schedule with Windows Task Scheduler.

-- 2. Daily full backup (job step).
DECLARE @full nvarchar(260) = N'D:\Backup\FertErp_full_' + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmm') + N'.bak';
BACKUP DATABASE FertErp TO DISK = @full
    WITH COMPRESSION, CHECKSUM, ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = FertErpBackupCert);

-- 3. Every 15 minutes (a separate job step; the first full backup must exist).
-- DECLARE @log nvarchar(260) = N'D:\Backup\FertErp_log_' + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmm') + N'.trn';
-- BACKUP LOG FertErp TO DISK = @log
--     WITH COMPRESSION, CHECKSUM, ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = FertErpBackupCert);

-- 4. Copy the files off-site after each job. Test a restore every month on another server and record the time taken.
