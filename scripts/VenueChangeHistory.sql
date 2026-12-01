-- Equivalent to 20261125120000_VenueChangeHistory.Up; caller owns the transaction.
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 15000;
DECLARE @lockResult int;
EXEC @lockResult=sp_getapplock @Resource=N'PastilVenueChangeHistoryMigration',
 @LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000;
IF @lockResult<0 THROW 51000,'Cannot acquire migration lock.',1;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory',N'U') IS NULL
 THROW 51000,'EF migration history is missing.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261123140000_RetireLegacyCompanion')
 THROW 51000,'Expected baseline migration is missing.',1;
IF OBJECT_ID(N'dbo.VenueChangeLogs',N'U') IS NULL
BEGIN
 IF EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261125120000_VenueChangeHistory')
  THROW 51000,'Migration is recorded but its table is missing.',1;
 CREATE TABLE dbo.VenueChangeLogs(
  Id bigint IDENTITY(1,1) NOT NULL,
  OccurredAtUtc datetime2 NOT NULL,
  ActorUserId bigint NOT NULL,
  ActorName nvarchar(200) NULL,
  ScopeKind nvarchar(16) NOT NULL,
  ScopeId bigint NOT NULL,
  Action nvarchar(32) NOT NULL,
  EntityType nvarchar(160) NOT NULL,
  EntityId nvarchar(200) NULL,
  ChangesJson nvarchar(max) NOT NULL,
  Source nvarchar(40) NOT NULL,
  CONSTRAINT PK_VenueChangeLogs PRIMARY KEY(Id)
 );
 CREATE INDEX IX_VenueChangeLogs_ScopeKind_ScopeId_OccurredAtUtc_Id
  ON dbo.VenueChangeLogs(ScopeKind,ScopeId,OccurredAtUtc,Id);
END;

DECLARE @expected TABLE(Name sysname,TypeName sysname,MaxLength smallint,Nullable bit,IdentityColumn bit);
INSERT @expected VALUES
 ('Id','bigint',8,0,1),('OccurredAtUtc','datetime2',8,0,0),('ActorUserId','bigint',8,0,0),
 ('ActorName','nvarchar',400,1,0),('ScopeKind','nvarchar',32,0,0),('ScopeId','bigint',8,0,0),
 ('Action','nvarchar',64,0,0),('EntityType','nvarchar',320,0,0),('EntityId','nvarchar',400,1,0),
 ('ChangesJson','nvarchar',-1,0,0),('Source','nvarchar',80,0,0);
IF EXISTS(
 SELECT 1 FROM @expected e FULL JOIN
 (SELECT name,TYPE_NAME(user_type_id) TypeName,max_length,is_nullable,is_identity FROM sys.columns
 WHERE object_id=OBJECT_ID(N'dbo.VenueChangeLogs')) c ON c.name=e.Name
 WHERE e.Name IS NULL OR c.name IS NULL OR e.TypeName<>c.TypeName OR e.MaxLength<>c.max_length
 OR e.Nullable<>c.is_nullable OR e.IdentityColumn<>c.is_identity)
 THROW 51000,'Venue history column schema does not match migration.',1;
IF IDENT_SEED(N'dbo.VenueChangeLogs')<>1 OR IDENT_INCR(N'dbo.VenueChangeLogs')<>1
 THROW 51000,'Unexpected identity configuration.',1;
IF NOT EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
 JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
 WHERE i.object_id=OBJECT_ID(N'dbo.VenueChangeLogs') AND i.is_primary_key=1 AND i.is_disabled=0
 AND c.name='Id' AND ic.key_ordinal=1)
 THROW 51000,'Venue history primary key is missing.',1;
DECLARE @indexId int=(SELECT index_id FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.VenueChangeLogs')
 AND name=N'IX_VenueChangeLogs_ScopeKind_ScopeId_OccurredAtUtc_Id' AND is_disabled=0 AND has_filter=0 AND is_unique=0);
IF @indexId IS NULL OR
 (SELECT COUNT(*) FROM sys.index_columns WHERE object_id=OBJECT_ID(N'dbo.VenueChangeLogs') AND index_id=@indexId)<>4 OR
 EXISTS(SELECT 1 FROM (VALUES(1,'ScopeKind'),(2,'ScopeId'),(3,'OccurredAtUtc'),(4,'Id')) e(Ordinal,Name)
 WHERE NOT EXISTS(SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
 WHERE ic.object_id=OBJECT_ID(N'dbo.VenueChangeLogs') AND ic.index_id=@indexId AND ic.key_ordinal=e.Ordinal
 AND c.name=e.Name AND ic.is_descending_key=0 AND ic.is_included_column=0))
 THROW 51000,'Venue history index does not match migration.',1;

IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261125120000_VenueChangeHistory')
 INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'20261125120000_VenueChangeHistory',N'9.0.0');
