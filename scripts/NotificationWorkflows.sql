BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE TABLE [CoachTrainingSessions] (
        [Id] bigint NOT NULL IDENTITY,
        [CoachReserveId] bigint NOT NULL,
        [SessionNumber] int NOT NULL,
        [ScheduledAt] datetime2 NOT NULL,
        [CompletedAtUtc] datetime2 NULL,
        [Cancelled] bit NOT NULL,
        [RecordedByUserId] bigint NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_CoachTrainingSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CoachTrainingSessions_Number] CHECK ([SessionNumber] > 0),
        CONSTRAINT [FK_CoachTrainingSessions_CoachReserves_CoachReserveId] FOREIGN KEY ([CoachReserveId]) REFERENCES [CoachReserves] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CoachTrainingSessions_Users_RecordedByUserId] FOREIGN KEY ([RecordedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE TABLE [NotificationCampaigns] (
        [Id] bigint NOT NULL IDENTITY,
        [Kind] int NOT NULL,
        [DeduplicationKey] nvarchar(120) NOT NULL,
        [Title] nvarchar(100) NOT NULL,
        [Body] nvarchar(500) NOT NULL,
        [StartsAtUtc] datetime2 NOT NULL,
        [EndsAtUtc] datetime2 NOT NULL,
        [HolidayFrom] date NULL,
        [HolidayTo] date NULL,
        [PetTypeId] bigint NULL,
        [Active] bit NOT NULL,
        [CreatedByAdminId] bigint NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [ApprovedAtUtc] datetime2 NULL,
        [ApprovedByAdminId] bigint NULL,
        CONSTRAINT [PK_NotificationCampaigns] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_NotificationCampaigns_Approval] CHECK ([Active] = 0 OR ([ApprovedAtUtc] IS NOT NULL AND [ApprovedByAdminId] IS NOT NULL)),
        CONSTRAINT [CK_NotificationCampaigns_Kind] CHECK (([Kind] = 1 AND [HolidayFrom] IS NOT NULL AND [HolidayTo] IS NOT NULL AND [HolidayTo] >= [HolidayFrom]) OR ([Kind] = 2 AND [PetTypeId] IS NOT NULL)),
        CONSTRAINT [CK_NotificationCampaigns_Window] CHECK ([EndsAtUtc] > [StartsAtUtc]),
        CONSTRAINT [FK_NotificationCampaigns_Pets_PetTypeId] FOREIGN KEY ([PetTypeId]) REFERENCES [Pets] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_NotificationCampaigns_Users_ApprovedByAdminId] FOREIGN KEY ([ApprovedByAdminId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_NotificationCampaigns_Users_CreatedByAdminId] FOREIGN KEY ([CreatedByAdminId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE TABLE [OrderDeliveryResolutions] (
        [Id] bigint NOT NULL IDENTITY,
        [ProductOrderId] nvarchar(450) NOT NULL,
        [ReportedAt] datetime2 NOT NULL,
        [Result] nvarchar(500) NOT NULL,
        [ResolvedByAdminId] bigint NOT NULL,
        [ResolvedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_OrderDeliveryResolutions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OrderDeliveryResolutions_ProductOrders_ProductOrderId] FOREIGN KEY ([ProductOrderId]) REFERENCES [ProductOrders] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_OrderDeliveryResolutions_Users_ResolvedByAdminId] FOREIGN KEY ([ResolvedByAdminId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE TABLE [PansionStayEvents] (
        [Id] bigint NOT NULL IDENTITY,
        [PansionReserveId] bigint NOT NULL,
        [Kind] int NOT NULL,
        [ReportDate] date NOT NULL,
        [Text] nvarchar(1000) NULL,
        [PictureId] bigint NULL,
        [RecordedByUserId] bigint NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_PansionStayEvents] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_PansionStayEvents_KindPicture] CHECK ([Kind] = 1 OR ([Kind] = 2 AND [PictureId] IS NOT NULL)),
        CONSTRAINT [FK_PansionStayEvents_PansionReserves_PansionReserveId] FOREIGN KEY ([PansionReserveId]) REFERENCES [PansionReserves] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PansionStayEvents_Pictures_PictureId] FOREIGN KEY ([PictureId]) REFERENCES [Pictures] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PansionStayEvents_Users_RecordedByUserId] FOREIGN KEY ([RecordedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_CoachTrainingSessions_Cancelled_ScheduledAt] ON [CoachTrainingSessions] ([Cancelled], [ScheduledAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CoachTrainingSessions_CoachReserveId_SessionNumber] ON [CoachTrainingSessions] ([CoachReserveId], [SessionNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_CoachTrainingSessions_RecordedByUserId] ON [CoachTrainingSessions] ([RecordedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_NotificationCampaigns_Active_StartsAtUtc_EndsAtUtc] ON [NotificationCampaigns] ([Active], [StartsAtUtc], [EndsAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_NotificationCampaigns_ApprovedByAdminId] ON [NotificationCampaigns] ([ApprovedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_NotificationCampaigns_CreatedByAdminId] ON [NotificationCampaigns] ([CreatedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE UNIQUE INDEX [IX_NotificationCampaigns_DeduplicationKey] ON [NotificationCampaigns] ([DeduplicationKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_NotificationCampaigns_PetTypeId] ON [NotificationCampaigns] ([PetTypeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE UNIQUE INDEX [IX_OrderDeliveryResolutions_ProductOrderId_ReportedAt] ON [OrderDeliveryResolutions] ([ProductOrderId], [ReportedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_OrderDeliveryResolutions_ResolvedAtUtc] ON [OrderDeliveryResolutions] ([ResolvedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_OrderDeliveryResolutions_ResolvedByAdminId] ON [OrderDeliveryResolutions] ([ResolvedByAdminId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_PansionStayEvents_CreatedAtUtc] ON [PansionStayEvents] ([CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PansionStayEvents_OneArrival] ON [PansionStayEvents] ([PansionReserveId]) WHERE [Kind] = 1');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PansionStayEvents_PansionReserveId_Kind_ReportDate] ON [PansionStayEvents] ([PansionReserveId], [Kind], [ReportDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_PansionStayEvents_PictureId] ON [PansionStayEvents] ([PictureId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    CREATE INDEX [IX_PansionStayEvents_RecordedByUserId] ON [PansionStayEvents] ([RecordedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119102143_NotificationWorkflows'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119102143_NotificationWorkflows', N'9.0.0');
END;

COMMIT;
GO

