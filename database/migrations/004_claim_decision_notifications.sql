-- Add decision event types and enqueue existing recorded decisions once.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'shared.ClaimEventOutbox', N'U') IS NULL THROW 50000, 'Claim event outbox is missing; apply earlier migrations first.', 1;
IF COL_LENGTH(N'shared.ClaimEventOutbox', N'EventType') IS NULL
    ALTER TABLE shared.ClaimEventOutbox ADD EventType nvarchar(20) NOT NULL CONSTRAINT DF_ClaimEventOutbox_EventType DEFAULT N'Submitted';
DECLARE @schema sysname, @tenant uniqueidentifier, @sql nvarchar(max);
DECLARE tenant_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT [Schema], Id FROM shared.Tenants WHERE [Schema] IN ('my','sg','kh','id','ph','th');
OPEN tenant_cursor;
FETCH NEXT FROM tenant_cursor INTO @schema, @tenant;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'INSERT INTO shared.ClaimEventOutbox (Id,TenantId,ClaimId,RecipientId,ClaimReference,EventType,OccurredAt,PublishedAt)
      SELECT NEWID(),@tenant,c.Id,c.ClaimantId,c.Reference,a.Action,a.At,NULL
      FROM ' + QUOTENAME(@schema) + N'.Claims c JOIN ' + QUOTENAME(@schema) + N'.ClaimAudit a ON a.ClaimId=c.Id
      WHERE a.Action IN (N''Approved'',N''Rejected'') AND NOT EXISTS
       (SELECT 1 FROM shared.ClaimEventOutbox e WHERE e.TenantId=@tenant AND e.ClaimId=c.Id AND e.EventType=a.Action);';
    EXEC sp_executesql @sql, N'@tenant uniqueidentifier', @tenant;
    FETCH NEXT FROM tenant_cursor INTO @schema, @tenant;
END;
CLOSE tenant_cursor;
DEALLOCATE tenant_cursor;
COMMIT TRANSACTION;
