-- Add durable event outbox and claimant notification inbox. Run after 001 and 002.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'shared.Users', N'U') IS NULL THROW 50000, 'The shared.Users table was not found.', 1;
IF OBJECT_ID(N'shared.ClaimEventOutbox', N'U') IS NULL
BEGIN
    CREATE TABLE shared.ClaimEventOutbox (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_ClaimEventOutbox PRIMARY KEY,
        TenantId uniqueidentifier NOT NULL REFERENCES shared.Tenants(Id),
        ClaimId uniqueidentifier NOT NULL,
        RecipientId uniqueidentifier NOT NULL REFERENCES shared.Users(Id),
        ClaimReference nvarchar(40) NOT NULL,
        OccurredAt datetimeoffset NOT NULL,
        PublishedAt datetimeoffset NULL
    );
    CREATE INDEX IX_ClaimEventOutbox_Pending ON shared.ClaimEventOutbox(PublishedAt, OccurredAt);
END;
IF OBJECT_ID(N'shared.ClaimNotifications', N'U') IS NULL
BEGIN
    CREATE TABLE shared.ClaimNotifications (
        EventId uniqueidentifier NOT NULL CONSTRAINT PK_ClaimNotifications PRIMARY KEY REFERENCES shared.ClaimEventOutbox(Id),
        TenantId uniqueidentifier NOT NULL REFERENCES shared.Tenants(Id),
        RecipientId uniqueidentifier NOT NULL REFERENCES shared.Users(Id),
        ClaimId uniqueidentifier NOT NULL,
        ClaimReference nvarchar(40) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );
    CREATE INDEX IX_ClaimNotifications_Recipient ON shared.ClaimNotifications(TenantId, RecipientId, CreatedAt DESC);
END;
COMMIT TRANSACTION;
