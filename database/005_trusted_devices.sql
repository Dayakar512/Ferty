-- 005_trusted_devices.sql
-- Trusted browsers for PIN-only sign-in. Run after 001 and 002.
-- A trusted browser skips the password and asks only for the authenticator code.
-- Only the SHA-256 hash of the random token is kept here; the token itself lives in a cookie on that browser.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.[TrustedDevices] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TrustedDevices PRIMARY KEY,
    [UserId] int NOT NULL,
    [TokenHash] nvarchar(64) NOT NULL,
    [Label] nvarchar(200) NOT NULL,
    [CreatedUtc] datetime2(3) NOT NULL,
    [LastUsedUtc] datetime2(3) NOT NULL,
    [ExpiresUtc] datetime2(3) NOT NULL
);

-- Deleting a user removes their trusted browsers.
ALTER TABLE dbo.[TrustedDevices]
    ADD CONSTRAINT FK_TrustedDevices_UserId FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] (Id) ON DELETE CASCADE;

-- A token hash identifies exactly one browser.
CREATE UNIQUE INDEX UX_TrustedDevices_TokenHash ON dbo.[TrustedDevices] ([TokenHash]);
CREATE INDEX IX_TrustedDevices_UserId ON dbo.[TrustedDevices] ([UserId]);

COMMIT TRANSACTION;
GO
