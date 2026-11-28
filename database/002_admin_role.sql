-- Non-destructive upgrade for databases created before the Admin role was added.
-- Run in the intended claims database; back it up first.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'shared.Users', N'U') IS NULL THROW 50000, 'The shared.Users table was not found.', 1;
IF OBJECT_ID(N'shared.CK_UserRole', N'C') IS NULL THROW 50000, 'The expected role constraint was not found; review the schema manually.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE object_id = OBJECT_ID(N'shared.CK_UserRole') AND definition LIKE N'%Admin%')
BEGIN
    ALTER TABLE shared.Users DROP CONSTRAINT CK_UserRole;
    ALTER TABLE shared.Users WITH CHECK ADD CONSTRAINT CK_UserRole CHECK ([Role] IN ('Admin', 'Officer', 'Claimant'));
END;
COMMIT TRANSACTION;
