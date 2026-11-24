CREATE TABLE dbo.ReservationTimeChanges (
 Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ReservationTimeChanges PRIMARY KEY,
 Kind nvarchar(16) NOT NULL,
 ReserveId bigint NOT NULL,
 CurrentStart datetime2 NULL,
 ProposedStart datetime2 NOT NULL,
 SlotId bigint NULL,
 Reason nvarchar(200) NULL,
 ProposedByUserId bigint NULL,
 RequestedAt datetime2 NOT NULL,
 Status nvarchar(16) NOT NULL,
 DecidedAt datetime2 NULL,
 CompanionHistoryId bigint NULL,
 CONSTRAINT FK_ReservationTimeChanges_CompanionReserveReschedules_CompanionHistoryId
 FOREIGN KEY (CompanionHistoryId) REFERENCES dbo.CompanionReserveReschedules(Id) ON DELETE SET NULL
);
CREATE UNIQUE INDEX IX_ReservationTimeChanges_Kind_ReserveId
 ON dbo.ReservationTimeChanges(Kind,ReserveId) WHERE Status=N'pending';
CREATE INDEX IX_ReservationTimeChanges_Kind_ReserveId_RequestedAt
 ON dbo.ReservationTimeChanges(Kind,ReserveId,RequestedAt);
CREATE INDEX IX_ReservationTimeChanges_CompanionHistoryId
 ON dbo.ReservationTimeChanges(CompanionHistoryId);

INSERT dbo.ReservationTimeChanges(Kind,ReserveId,CurrentStart,ProposedStart,RequestedAt,Status)
 SELECT N'clinic',Id,OriginalDoDate,DoDate,LastRescheduleDate,N'applied'
 FROM dbo.ClinicReserves WHERE RescheduleCount>0 AND OriginalDoDate IS NOT NULL AND LastRescheduleDate IS NOT NULL;
INSERT dbo.ReservationTimeChanges(Kind,ReserveId,CurrentStart,ProposedStart,RequestedAt,Status)
 SELECT N'coach',Id,OriginalDoDate,DoDate,LastRescheduleDate,N'applied'
 FROM dbo.CoachReserves WHERE RescheduleCount>0 AND OriginalDoDate IS NOT NULL AND LastRescheduleDate IS NOT NULL;
INSERT dbo.ReservationTimeChanges(Kind,ReserveId,CurrentStart,ProposedStart,RequestedAt,Status)
 SELECT N'groomer',Id,OriginalDoDate,DoDate,LastRescheduleDate,N'applied'
 FROM dbo.GroomerReserves WHERE RescheduleCount>0 AND OriginalDoDate IS NOT NULL AND LastRescheduleDate IS NOT NULL;

IF EXISTS (SELECT 1 FROM dbo.PushTypes WHERE (Id=262 AND Label<>N'PushReserveTimeChange')
 OR (Id<>262 AND Label=N'PushReserveTimeChange'))
 THROW 51000,'PushReserveTimeChange ID collision',1;
IF NOT EXISTS (SELECT 1 FROM dbo.PushTypes WHERE Id=262)
BEGIN
 SET IDENTITY_INSERT dbo.PushTypes ON;
 INSERT dbo.PushTypes(Id,Name,Label) VALUES(262,N'پیشنهاد و پاسخ تغییر زمان رزرو',N'PushReserveTimeChange');
 SET IDENTITY_INSERT dbo.PushTypes OFF;
END;
IF NOT EXISTS (SELECT 1 FROM dbo.PushPatterns WHERE PushTypeId=262)
 INSERT dbo.PushPatterns(PushTypeId,Title,Body,Url,Tag,IsActive)
 VALUES(262,N'تغییر زمان رزرو',N'{0}، {1}',N'{2}',N'reserve-time-change',1);
INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion)
 VALUES(N'20261122160000_ReservationTimeChanges',N'9.0.0');
