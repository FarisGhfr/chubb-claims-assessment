-- Run in a new, dedicated ChubbClaims database. This script refuses to overwrite tables.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF SCHEMA_ID(N'shared') IS NULL EXEC(N'CREATE SCHEMA [shared]');
IF OBJECT_ID(N'shared.Tenants', N'U') IS NOT NULL THROW 50000, 'Initial schema already exists; use versioned migrations.', 1;
CREATE TABLE shared.Tenants (Id uniqueidentifier NOT NULL PRIMARY KEY, Name nvarchar(100) NOT NULL, [Schema] nvarchar(2) NOT NULL UNIQUE);
CREATE TABLE shared.Users (Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL REFERENCES shared.Tenants(Id), Username nvarchar(200) NOT NULL, NormalizedUsername nvarchar(200) NOT NULL, PasswordHash nvarchar(500) NOT NULL, [Role] nvarchar(30) NOT NULL, MustChangePassword bit NOT NULL, TokenVersion int NOT NULL, IsActive bit NOT NULL, CONSTRAINT UQ_UserTenant UNIQUE(TenantId, NormalizedUsername), CONSTRAINT CK_UserRole CHECK ([Role] IN ('Admin', 'Officer', 'Claimant')));
CREATE TABLE shared.ClaimEventOutbox (
    Id uniqueidentifier NOT NULL CONSTRAINT PK_ClaimEventOutbox PRIMARY KEY,
    TenantId uniqueidentifier NOT NULL REFERENCES shared.Tenants(Id),
    ClaimId uniqueidentifier NOT NULL,
    RecipientId uniqueidentifier NOT NULL REFERENCES shared.Users(Id),
    ClaimReference nvarchar(40) NOT NULL,
    EventType nvarchar(20) NOT NULL CONSTRAINT DF_ClaimEventOutbox_EventType DEFAULT N'Submitted',
    OccurredAt datetimeoffset NOT NULL,
    PublishedAt datetimeoffset NULL
);
CREATE INDEX IX_ClaimEventOutbox_Pending ON shared.ClaimEventOutbox(PublishedAt, OccurredAt);
CREATE TABLE shared.ClaimNotifications (
    EventId uniqueidentifier NOT NULL CONSTRAINT PK_ClaimNotifications PRIMARY KEY REFERENCES shared.ClaimEventOutbox(Id),
    TenantId uniqueidentifier NOT NULL REFERENCES shared.Tenants(Id),
    RecipientId uniqueidentifier NOT NULL REFERENCES shared.Users(Id),
    ClaimId uniqueidentifier NOT NULL,
    ClaimReference nvarchar(40) NOT NULL,
    CreatedAt datetimeoffset NOT NULL
);
CREATE INDEX IX_ClaimNotifications_Recipient ON shared.ClaimNotifications(TenantId, RecipientId, CreatedAt DESC);
INSERT INTO shared.Tenants (Id,Name,[Schema]) VALUES (NEWID(),'Malaysia','my'), (NEWID(),'Singapore','sg'), (NEWID(),'Cambodia','kh'), (NEWID(),'Indonesia','id'), (NEWID(),'Philippines','ph'), (NEWID(),'Thailand','th');
DECLARE @schema sysname, @sql nvarchar(max);
DECLARE tenants CURSOR LOCAL FAST_FORWARD FOR SELECT [Schema] FROM shared.Tenants;
OPEN tenants; FETCH NEXT FROM tenants INTO @schema;
WHILE @@FETCH_STATUS = 0
BEGIN
  IF SCHEMA_ID(@schema) IS NULL
  BEGIN
    SET @sql = N'CREATE SCHEMA ' + QUOTENAME(@schema);
    EXEC sp_executesql @sql;
  END;
  SET @sql = N'CREATE TABLE '+QUOTENAME(@schema)+N'.Claimants (Id uniqueidentifier NOT NULL PRIMARY KEY, Name nvarchar(200) NOT NULL);
  CREATE TABLE '+QUOTENAME(@schema)+N'.Claims (Id uniqueidentifier NOT NULL PRIMARY KEY, Reference nvarchar(40) NOT NULL UNIQUE, ClaimantId uniqueidentifier NOT NULL REFERENCES '+QUOTENAME(@schema)+N'.Claimants(Id), Type int NOT NULL, PolicyNumber nvarchar(100) NOT NULL, IncidentDate date NOT NULL, Description nvarchar(4000) NOT NULL, EstimatedLoss decimal(18,2) NOT NULL, Currency nvarchar(3) NOT NULL, ExtensionData nvarchar(max) NOT NULL, Status int NOT NULL, AssignedOfficerId uniqueidentifier NULL, SubmittedAt datetimeoffset NOT NULL, ApprovedAmount decimal(18,2) NULL, DecisionNote nvarchar(4000) NULL, DecidedBy uniqueidentifier NULL, DecidedAt datetimeoffset NULL, Version rowversion NOT NULL, CONSTRAINT '+QUOTENAME('CK_ClaimsJson_'+@schema)+N' CHECK (ISJSON(ExtensionData)=1));
  CREATE TABLE '+QUOTENAME(@schema)+N'.ClaimAudit (Id uniqueidentifier NOT NULL PRIMARY KEY, ClaimId uniqueidentifier NOT NULL REFERENCES '+QUOTENAME(@schema)+N'.Claims(Id), ActorId uniqueidentifier NOT NULL, Action nvarchar(100) NOT NULL, PreviousOfficerId uniqueidentifier NULL, NewOfficerId uniqueidentifier NULL, At datetimeoffset NOT NULL);
  CREATE INDEX '+QUOTENAME('IX_ClaimAudit_ClaimId_'+@schema)+N' ON '+QUOTENAME(@schema)+N'.ClaimAudit(ClaimId);';
  EXEC sp_executesql @sql;
  FETCH NEXT FROM tenants INTO @schema;
END
CLOSE tenants; DEALLOCATE tenants;
COMMIT TRANSACTION;
