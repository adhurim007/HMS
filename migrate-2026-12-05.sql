IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Appointments] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [DoctorId] int NULL,
        [DepartmentId] int NULL,
        [ScheduledStart] datetime2 NOT NULL,
        [ScheduledEnd] datetime2 NULL,
        [Status] int NOT NULL,
        [Reason] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Appointments] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] int NOT NULL IDENTITY,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Facilities] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Code] nvarchar(50) NULL,
        [Address] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Facilities] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Invoices] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceNumber] nvarchar(50) NOT NULL,
        [PatientId] int NOT NULL,
        [InvoiceDate] datetime2 NOT NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [PaidAmount] decimal(18,2) NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Invoices] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Patients] (
        [Id] int NOT NULL IDENTITY,
        [MedicalRecordNumber] nvarchar(50) NOT NULL,
        [FullName] nvarchar(200) NOT NULL,
        [DateOfBirth] datetime2 NULL,
        [Gender] int NOT NULL,
        [Phone] nvarchar(50) NULL,
        [Email] nvarchar(200) NULL,
        [Address] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Patients] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Products] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(50) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [GenericName] nvarchar(200) NULL,
        [Strength] nvarchar(100) NULL,
        [Unit] nvarchar(50) NULL,
        [DefaultSalePrice] decimal(18,2) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Products] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [ServiceItems] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(50) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Price] decimal(18,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_ServiceItems] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [StaffMembers] (
        [Id] int NOT NULL IDENTITY,
        [FullName] nvarchar(200) NOT NULL,
        [StaffType] int NOT NULL,
        [Phone] nvarchar(50) NULL,
        [Email] nvarchar(200) NULL,
        [UserId] int NULL,
        [DepartmentId] int NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StaffMembers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [StockMovements] (
        [Id] int NOT NULL IDENTITY,
        [ProductId] int NOT NULL,
        [StockBatchId] int NULL,
        [Type] int NOT NULL,
        [Quantity] int NOT NULL,
        [Reason] nvarchar(500) NULL,
        [MovementDate] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StockMovements] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] int NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] int NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] int NOT NULL,
        [RoleId] int NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] int NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Departments] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Code] nvarchar(50) NULL,
        [FacilityId] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Departments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Departments_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [InvoiceItems] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [ServiceItemId] int NULL,
        [ProductId] int NULL,
        [Description] nvarchar(500) NOT NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [Quantity] decimal(18,2) NOT NULL,
        [LineTotal] decimal(18,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_InvoiceItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InvoiceItems_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Payments] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [PaymentDate] datetime2 NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Method] nvarchar(50) NULL,
        [Reference] nvarchar(200) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Payments_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [Visits] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [DoctorId] int NULL,
        [VisitDate] datetime2 NOT NULL,
        [ChiefComplaint] nvarchar(500) NULL,
        [Notes] nvarchar(max) NULL,
        [Diagnosis] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Visits] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Visits_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [StockBatches] (
        [Id] int NOT NULL IDENTITY,
        [ProductId] int NOT NULL,
        [BatchNumber] nvarchar(100) NULL,
        [ExpiryDate] datetime2 NULL,
        [QuantityOnHand] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StockBatches] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StockBatches_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE TABLE [DoctorProfiles] (
        [Id] int NOT NULL IDENTITY,
        [StaffMemberId] int NOT NULL,
        [Specialty] nvarchar(200) NULL,
        [LicenseNumber] nvarchar(100) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DoctorProfiles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorProfiles_StaffMembers_StaffMemberId] FOREIGN KEY ([StaffMemberId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Appointments_ScheduledStart] ON [Appointments] ([ScheduledStart]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Departments_FacilityId] ON [Departments] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DoctorProfiles_StaffMemberId] ON [DoctorProfiles] ([StaffMemberId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InvoiceItems_InvoiceId] ON [InvoiceItems] ([InvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Invoices_InvoiceNumber] ON [Invoices] ([InvoiceNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Patients_MedicalRecordNumber] ON [Patients] ([MedicalRecordNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_InvoiceId] ON [Payments] ([InvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Products_Code] ON [Products] ([Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ServiceItems_Code] ON [ServiceItems] ([Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockBatches_ExpiryDate] ON [StockBatches] ([ExpiryDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockBatches_ProductId] ON [StockBatches] ([ProductId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockMovements_MovementDate] ON [StockMovements] ([MovementDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Visits_PatientId] ON [Visits] ([PatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304092952_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260304092952_InitialCreate', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304122602_AddMenuManagement'
)
BEGIN
    CREATE TABLE [Menus] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [MenuKey] nvarchar(100) NOT NULL,
        [Url] nvarchar(500) NULL,
        [ParentId] int NULL,
        [DisplayOrder] int NOT NULL,
        [Icon] nvarchar(100) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Menus] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Menus_Menus_ParentId] FOREIGN KEY ([ParentId]) REFERENCES [Menus] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304122602_AddMenuManagement'
)
BEGIN
    CREATE TABLE [RoleMenus] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] int NOT NULL,
        [MenuId] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_RoleMenus] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RoleMenus_Menus_MenuId] FOREIGN KEY ([MenuId]) REFERENCES [Menus] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304122602_AddMenuManagement'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Menus_MenuKey] ON [Menus] ([MenuKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304122602_AddMenuManagement'
)
BEGIN
    CREATE INDEX [IX_Menus_ParentId] ON [Menus] ([ParentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304122602_AddMenuManagement'
)
BEGIN
    CREATE INDEX [IX_RoleMenus_MenuId] ON [RoleMenus] ([MenuId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304122602_AddMenuManagement'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RoleMenus_RoleId_MenuId] ON [RoleMenus] ([RoleId], [MenuId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260304122602_AddMenuManagement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260304122602_AddMenuManagement', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309100302_UpdateLanguage'
)
BEGIN
    CREATE TABLE [Languages] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(10) NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [IsDefault] bit NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Languages] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309100302_UpdateLanguage'
)
BEGIN
    CREATE TABLE [Translations] (
        [Id] int NOT NULL IDENTITY,
        [LanguageCode] nvarchar(10) NOT NULL,
        [Key] nvarchar(200) NOT NULL,
        [Value] nvarchar(1000) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Translations] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309100302_UpdateLanguage'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Languages_Code] ON [Languages] ([Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309100302_UpdateLanguage'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Translations_LanguageCode_Key] ON [Translations] ([LanguageCode], [Key]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309100302_UpdateLanguage'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260309100302_UpdateLanguage', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309112324_AddAuditLogs'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] int NOT NULL IDENTITY,
        [EntityType] nvarchar(200) NOT NULL,
        [EntityId] int NOT NULL,
        [Action] nvarchar(50) NOT NULL,
        [UserName] nvarchar(256) NULL,
        [UserIdInt] int NULL,
        [PatientId] int NULL,
        [Description] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309112324_AddAuditLogs'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_CreatedAt] ON [AuditLogs] ([CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309112324_AddAuditLogs'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EntityId] ON [AuditLogs] ([EntityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309112324_AddAuditLogs'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EntityType] ON [AuditLogs] ([EntityType]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309112324_AddAuditLogs'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_PatientId] ON [AuditLogs] ([PatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260309112324_AddAuditLogs'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260309112324_AddAuditLogs', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310120043_AddVisitServices'
)
BEGIN
    CREATE TABLE [VisitServices] (
        [Id] int NOT NULL IDENTITY,
        [VisitId] int NOT NULL,
        [ServiceItemId] int NOT NULL,
        [Quantity] int NOT NULL DEFAULT 1,
        [UnitPrice] decimal(18,2) NOT NULL,
        [Notes] nvarchar(max) NULL,
        [IsBilled] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_VisitServices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_VisitServices_Visits_VisitId] FOREIGN KEY ([VisitId]) REFERENCES [Visits] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310120043_AddVisitServices'
)
BEGIN
    CREATE INDEX [IX_VisitServices_VisitId] ON [VisitServices] ([VisitId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310120043_AddVisitServices'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260310120043_AddVisitServices', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310132459_AddServiceAssignments'
)
BEGIN
    CREATE TABLE [DepartmentServices] (
        [Id] int NOT NULL IDENTITY,
        [DepartmentId] int NOT NULL,
        [ServiceItemId] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DepartmentServices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DepartmentServices_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_DepartmentServices_ServiceItems_ServiceItemId] FOREIGN KEY ([ServiceItemId]) REFERENCES [ServiceItems] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310132459_AddServiceAssignments'
)
BEGIN
    CREATE TABLE [DoctorServices] (
        [Id] int NOT NULL IDENTITY,
        [StaffMemberId] int NOT NULL,
        [ServiceItemId] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DoctorServices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorServices_ServiceItems_ServiceItemId] FOREIGN KEY ([ServiceItemId]) REFERENCES [ServiceItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_DoctorServices_StaffMembers_StaffMemberId] FOREIGN KEY ([StaffMemberId]) REFERENCES [StaffMembers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310132459_AddServiceAssignments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DepartmentServices_DepartmentId_ServiceItemId] ON [DepartmentServices] ([DepartmentId], [ServiceItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310132459_AddServiceAssignments'
)
BEGIN
    CREATE INDEX [IX_DepartmentServices_ServiceItemId] ON [DepartmentServices] ([ServiceItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310132459_AddServiceAssignments'
)
BEGIN
    CREATE INDEX [IX_DoctorServices_ServiceItemId] ON [DoctorServices] ([ServiceItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310132459_AddServiceAssignments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DoctorServices_StaffMemberId_ServiceItemId] ON [DoctorServices] ([StaffMemberId], [ServiceItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310132459_AddServiceAssignments'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260310132459_AddServiceAssignments', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310154751_AddUserNotificationReads'
)
BEGIN
    CREATE TABLE [UserNotificationReads] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [NotificationType] nvarchar(64) NOT NULL,
        [NotificationKey] nvarchar(128) NOT NULL,
        [ReadAt] datetime2 NOT NULL,
        CONSTRAINT [PK_UserNotificationReads] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310154751_AddUserNotificationReads'
)
BEGIN
    CREATE UNIQUE INDEX [IX_UserNotificationReads_UserId_NotificationType_NotificationKey] ON [UserNotificationReads] ([UserId], [NotificationType], [NotificationKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260310154751_AddUserNotificationReads'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260310154751_AddUserNotificationReads', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    CREATE TABLE [Prescriptions] (
        [Id] int NOT NULL IDENTITY,
        [VisitId] int NOT NULL,
        [PatientId] int NOT NULL,
        [DoctorId] int NULL,
        [Notes] nvarchar(2000) NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Prescriptions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Prescriptions_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Prescriptions_StaffMembers_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Prescriptions_Visits_VisitId] FOREIGN KEY ([VisitId]) REFERENCES [Visits] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    CREATE TABLE [PrescriptionItems] (
        [Id] int NOT NULL IDENTITY,
        [PrescriptionId] int NOT NULL,
        [ProductId] int NOT NULL,
        [ProductName] nvarchar(256) NOT NULL,
        [Dosage] nvarchar(256) NULL,
        [Frequency] nvarchar(256) NULL,
        [Duration] nvarchar(256) NULL,
        [Quantity] int NOT NULL,
        [Instructions] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PrescriptionItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PrescriptionItems_Prescriptions_PrescriptionId] FOREIGN KEY ([PrescriptionId]) REFERENCES [Prescriptions] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_PrescriptionItems_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    CREATE INDEX [IX_PrescriptionItems_PrescriptionId] ON [PrescriptionItems] ([PrescriptionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    CREATE INDEX [IX_PrescriptionItems_ProductId] ON [PrescriptionItems] ([ProductId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    CREATE INDEX [IX_Prescriptions_DoctorId] ON [Prescriptions] ([DoctorId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    CREATE INDEX [IX_Prescriptions_PatientId] ON [Prescriptions] ([PatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    CREATE INDEX [IX_Prescriptions_VisitId] ON [Prescriptions] ([VisitId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313103255_AddPrescriptions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260313103255_AddPrescriptions', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313144020_AddPatientClinicalDetails'
)
BEGIN
    ALTER TABLE [Patients] ADD [Allergies] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313144020_AddPatientClinicalDetails'
)
BEGIN
    ALTER TABLE [Patients] ADD [BloodGroup] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313144020_AddPatientClinicalDetails'
)
BEGIN
    ALTER TABLE [Patients] ADD [ChronicConditions] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260313144020_AddPatientClinicalDetails'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260313144020_AddPatientClinicalDetails', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260317131113_AddDoctorRevenueRules'
)
BEGIN
    CREATE TABLE [DoctorRevenueRules] (
        [Id] int NOT NULL IDENTITY,
        [DoctorId] int NULL,
        [DepartmentId] int NULL,
        [ServiceItemId] int NULL,
        [MinVisitsPerDay] int NOT NULL,
        [MaxVisitsPerDay] int NULL,
        [DoctorSharePercent] decimal(5,2) NOT NULL,
        [HospitalSharePercent] decimal(5,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [ValidFrom] datetime2 NULL,
        [ValidTo] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DoctorRevenueRules] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorRevenueRules_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DoctorRevenueRules_ServiceItems_ServiceItemId] FOREIGN KEY ([ServiceItemId]) REFERENCES [ServiceItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DoctorRevenueRules_StaffMembers_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260317131113_AddDoctorRevenueRules'
)
BEGIN
    CREATE INDEX [IX_DoctorRevenueRules_DepartmentId] ON [DoctorRevenueRules] ([DepartmentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260317131113_AddDoctorRevenueRules'
)
BEGIN
    CREATE INDEX [IX_DoctorRevenueRules_DoctorId] ON [DoctorRevenueRules] ([DoctorId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260317131113_AddDoctorRevenueRules'
)
BEGIN
    CREATE INDEX [IX_DoctorRevenueRules_ServiceItemId] ON [DoctorRevenueRules] ([ServiceItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260317131113_AddDoctorRevenueRules'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260317131113_AddDoctorRevenueRules', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260318130932_AddDoctorRevenueShares'
)
BEGIN
    CREATE TABLE [DoctorRevenueShares] (
        [Id] int NOT NULL IDENTITY,
        [DoctorId] int NOT NULL,
        [InvoiceId] int NOT NULL,
        [VisitId] int NULL,
        [Date] datetime2 NOT NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [DoctorAmount] decimal(18,2) NOT NULL,
        [HospitalAmount] decimal(18,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DoctorRevenueShares] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorRevenueShares_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_DoctorRevenueShares_StaffMembers_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DoctorRevenueShares_Visits_VisitId] FOREIGN KEY ([VisitId]) REFERENCES [Visits] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260318130932_AddDoctorRevenueShares'
)
BEGIN
    CREATE INDEX [IX_DoctorRevenueShares_DoctorId] ON [DoctorRevenueShares] ([DoctorId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260318130932_AddDoctorRevenueShares'
)
BEGIN
    CREATE INDEX [IX_DoctorRevenueShares_InvoiceId] ON [DoctorRevenueShares] ([InvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260318130932_AddDoctorRevenueShares'
)
BEGIN
    CREATE INDEX [IX_DoctorRevenueShares_VisitId] ON [DoctorRevenueShares] ([VisitId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260318130932_AddDoctorRevenueShares'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260318130932_AddDoctorRevenueShares', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    ALTER TABLE [Payments] ADD [InstallmentItemId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    CREATE TABLE [InstallmentPlans] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [PatientId] int NOT NULL,
        [StartDate] datetime2 NOT NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_InstallmentPlans] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InstallmentPlans_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    CREATE TABLE [InstallmentItems] (
        [Id] int NOT NULL IDENTITY,
        [InstallmentPlanId] int NOT NULL,
        [DueDate] datetime2 NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [PaidAmount] decimal(18,2) NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_InstallmentItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InstallmentItems_InstallmentPlans_InstallmentPlanId] FOREIGN KEY ([InstallmentPlanId]) REFERENCES [InstallmentPlans] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    CREATE INDEX [IX_Payments_InstallmentItemId] ON [Payments] ([InstallmentItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    CREATE INDEX [IX_InstallmentItems_InstallmentPlanId] ON [InstallmentItems] ([InstallmentPlanId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    CREATE INDEX [IX_InstallmentPlans_InvoiceId] ON [InstallmentPlans] ([InvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_InstallmentItems_InstallmentItemId] FOREIGN KEY ([InstallmentItemId]) REFERENCES [InstallmentItems] ([Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260319083524_AddInstallments'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260319083524_AddInstallments', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323084623_AddDiagnosticsModule'
)
BEGIN
    CREATE TABLE [DiagnosticTests] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(50) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Type] int NOT NULL,
        [Price] decimal(18,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DiagnosticTests] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323084623_AddDiagnosticsModule'
)
BEGIN
    CREATE TABLE [DiagnosticOrders] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [VisitId] int NULL,
        [DoctorId] int NULL,
        [DiagnosticTestId] int NOT NULL,
        [OrderedAt] datetime2 NOT NULL,
        [ResultValue] nvarchar(200) NULL,
        [ResultNotes] nvarchar(2000) NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DiagnosticOrders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DiagnosticOrders_DiagnosticTests_DiagnosticTestId] FOREIGN KEY ([DiagnosticTestId]) REFERENCES [DiagnosticTests] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323084623_AddDiagnosticsModule'
)
BEGIN
    CREATE INDEX [IX_DiagnosticOrders_DiagnosticTestId] ON [DiagnosticOrders] ([DiagnosticTestId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323084623_AddDiagnosticsModule'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DiagnosticTests_Code] ON [DiagnosticTests] ([Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323084623_AddDiagnosticsModule'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260323084623_AddDiagnosticsModule', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [ContrastRequired] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [Description] nvarchar(2000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [DurationMinutes] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [ImagingCategoryId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [PriorPreparationRequired] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticOrders] ADD [ClinicalIndication] nvarchar(2000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticOrders] ADD [Priority] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE TABLE [ImagingCategories] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(50) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Description] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_ImagingCategories] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE TABLE [RadiologyAppointments] (
        [Id] int NOT NULL IDENTITY,
        [DiagnosticOrderId] int NOT NULL,
        [AppointmentDate] datetime2 NOT NULL,
        [Room] nvarchar(100) NOT NULL,
        [Equipment] nvarchar(200) NOT NULL,
        [RadiologistId] int NULL,
        [TechnicianId] int NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_RadiologyAppointments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RadiologyAppointments_DiagnosticOrders_DiagnosticOrderId] FOREIGN KEY ([DiagnosticOrderId]) REFERENCES [DiagnosticOrders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE TABLE [RadiologyStudies] (
        [Id] int NOT NULL IDENTITY,
        [RadiologyAppointmentId] int NOT NULL,
        [ExecutionDate] datetime2 NOT NULL,
        [EquipmentUsed] nvarchar(200) NOT NULL,
        [TechnicianId] int NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_RadiologyStudies] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RadiologyStudies_RadiologyAppointments_RadiologyAppointmentId] FOREIGN KEY ([RadiologyAppointmentId]) REFERENCES [RadiologyAppointments] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE TABLE [RadiologyAttachments] (
        [Id] int NOT NULL IDENTITY,
        [RadiologyStudyId] int NOT NULL,
        [FilePathOrUrl] nvarchar(2000) NOT NULL,
        [FileType] nvarchar(100) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [ThumbnailPath] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_RadiologyAttachments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RadiologyAttachments_RadiologyStudies_RadiologyStudyId] FOREIGN KEY ([RadiologyStudyId]) REFERENCES [RadiologyStudies] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE TABLE [RadiologyReports] (
        [Id] int NOT NULL IDENTITY,
        [RadiologyStudyId] int NOT NULL,
        [Findings] nvarchar(4000) NOT NULL,
        [Conclusion] nvarchar(3000) NOT NULL,
        [Recommendations] nvarchar(3000) NULL,
        [ReportedById] int NOT NULL,
        [ValidatedById] int NULL,
        [ReportDate] datetime2 NOT NULL,
        [ValidatedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_RadiologyReports] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RadiologyReports_RadiologyStudies_RadiologyStudyId] FOREIGN KEY ([RadiologyStudyId]) REFERENCES [RadiologyStudies] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE INDEX [IX_DiagnosticTests_ImagingCategoryId] ON [DiagnosticTests] ([ImagingCategoryId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ImagingCategories_Code] ON [ImagingCategories] ([Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE INDEX [IX_RadiologyAppointments_DiagnosticOrderId] ON [RadiologyAppointments] ([DiagnosticOrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE INDEX [IX_RadiologyAttachments_RadiologyStudyId] ON [RadiologyAttachments] ([RadiologyStudyId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE INDEX [IX_RadiologyReports_RadiologyStudyId] ON [RadiologyReports] ([RadiologyStudyId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    CREATE INDEX [IX_RadiologyStudies_RadiologyAppointmentId] ON [RadiologyStudies] ([RadiologyAppointmentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD CONSTRAINT [FK_DiagnosticTests_ImagingCategories_ImagingCategoryId] FOREIGN KEY ([ImagingCategoryId]) REFERENCES [ImagingCategories] ([Id]) ON DELETE SET NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323121304_AddRadiologyPhase1'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260323121304_AddRadiologyPhase1', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE TABLE [LaboratoryOrders] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [VisitId] int NULL,
        [ReferringDoctorId] int NULL,
        [OrderedAt] datetime2 NOT NULL,
        [Priority] int NOT NULL,
        [ClinicalIndication] nvarchar(2000) NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [IsPaid] bit NOT NULL,
        [PaidAt] datetime2 NULL,
        [PaymentMethod] nvarchar(100) NULL,
        [ValidatedById] int NULL,
        [ValidatedAt] datetime2 NULL,
        [DeliveredAt] datetime2 NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_LaboratoryOrders] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE TABLE [LaboratoryOrderItems] (
        [Id] int NOT NULL IDENTITY,
        [LaboratoryOrderId] int NOT NULL,
        [DiagnosticTestId] int NOT NULL,
        [Price] decimal(18,2) NOT NULL,
        [Notes] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_LaboratoryOrderItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LaboratoryOrderItems_DiagnosticTests_DiagnosticTestId] FOREIGN KEY ([DiagnosticTestId]) REFERENCES [DiagnosticTests] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LaboratoryOrderItems_LaboratoryOrders_LaboratoryOrderId] FOREIGN KEY ([LaboratoryOrderId]) REFERENCES [LaboratoryOrders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE TABLE [LaboratorySamples] (
        [Id] int NOT NULL IDENTITY,
        [LaboratoryOrderId] int NOT NULL,
        [SampleType] nvarchar(100) NOT NULL,
        [CollectedAt] datetime2 NOT NULL,
        [CollectedById] int NOT NULL,
        [SampleBarcode] nvarchar(100) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_LaboratorySamples] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LaboratorySamples_LaboratoryOrders_LaboratoryOrderId] FOREIGN KEY ([LaboratoryOrderId]) REFERENCES [LaboratoryOrders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE TABLE [LaboratoryResults] (
        [Id] int NOT NULL IDENTITY,
        [LaboratoryOrderItemId] int NOT NULL,
        [LaboratorySampleId] int NOT NULL,
        [Value] nvarchar(200) NOT NULL,
        [Unit] nvarchar(50) NULL,
        [ReferenceRange] nvarchar(100) NULL,
        [Flag] int NOT NULL,
        [EnteredById] int NOT NULL,
        [EnteredAt] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_LaboratoryResults] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LaboratoryResults_LaboratoryOrderItems_LaboratoryOrderItemId] FOREIGN KEY ([LaboratoryOrderItemId]) REFERENCES [LaboratoryOrderItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_LaboratoryResults_LaboratorySamples_LaboratorySampleId] FOREIGN KEY ([LaboratorySampleId]) REFERENCES [LaboratorySamples] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_LaboratoryOrderItems_DiagnosticTestId] ON [LaboratoryOrderItems] ([DiagnosticTestId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_LaboratoryOrderItems_LaboratoryOrderId] ON [LaboratoryOrderItems] ([LaboratoryOrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_LaboratoryResults_LaboratoryOrderItemId] ON [LaboratoryResults] ([LaboratoryOrderItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_LaboratoryResults_LaboratorySampleId] ON [LaboratoryResults] ([LaboratorySampleId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_LaboratorySamples_LaboratoryOrderId] ON [LaboratorySamples] ([LaboratoryOrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LaboratorySamples_SampleBarcode] ON [LaboratorySamples] ([SampleBarcode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323131627_AddLaboratoryWorkflow'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260323131627_AddLaboratoryWorkflow', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    ALTER TABLE [RadiologyAppointments] DROP CONSTRAINT [FK_RadiologyAppointments_DiagnosticOrders_DiagnosticOrderId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    ALTER TABLE [DiagnosticOrders] DROP CONSTRAINT [PK_DiagnosticOrders];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    EXEC sp_rename N'[DiagnosticOrders]', N'RadiologyOrders';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    EXEC sp_rename N'[RadiologyOrders].[IX_DiagnosticOrders_DiagnosticTestId]', N'IX_RadiologyOrders_DiagnosticTestId', N'INDEX';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    EXEC sp_rename N'[RadiologyAppointments].[DiagnosticOrderId]', N'RadiologyOrderId', N'COLUMN';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    EXEC sp_rename N'[RadiologyAppointments].[IX_RadiologyAppointments_DiagnosticOrderId]', N'IX_RadiologyAppointments_RadiologyOrderId', N'INDEX';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    ALTER TABLE [RadiologyOrders] ADD CONSTRAINT [PK_RadiologyOrders] PRIMARY KEY ([Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    ALTER TABLE [RadiologyAppointments] ADD CONSTRAINT [FK_RadiologyAppointments_RadiologyOrders_RadiologyOrderId] FOREIGN KEY ([RadiologyOrderId]) REFERENCES [RadiologyOrders] ([Id]) ON DELETE CASCADE;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260323133414_OptimizeRadiologyOrderNaming'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260323133414_OptimizeRadiologyOrderNaming', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    ALTER TABLE [DiagnosticTests] DROP CONSTRAINT [FK_DiagnosticTests_ImagingCategories_ImagingCategoryId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DROP TABLE [ImagingCategories];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DROP TABLE [RadiologyAttachments];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DROP TABLE [RadiologyReports];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DROP TABLE [RadiologyStudies];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DROP TABLE [RadiologyAppointments];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DROP TABLE [RadiologyOrders];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DROP INDEX [IX_DiagnosticTests_ImagingCategoryId] ON [DiagnosticTests];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DECLARE @var0 sysname;
    SELECT @var0 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DiagnosticTests]') AND [c].[name] = N'ContrastRequired');
    IF @var0 IS NOT NULL EXEC(N'ALTER TABLE [DiagnosticTests] DROP CONSTRAINT [' + @var0 + '];');
    ALTER TABLE [DiagnosticTests] DROP COLUMN [ContrastRequired];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DECLARE @var1 sysname;
    SELECT @var1 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DiagnosticTests]') AND [c].[name] = N'Description');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [DiagnosticTests] DROP CONSTRAINT [' + @var1 + '];');
    ALTER TABLE [DiagnosticTests] DROP COLUMN [Description];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DECLARE @var2 sysname;
    SELECT @var2 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DiagnosticTests]') AND [c].[name] = N'DurationMinutes');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [DiagnosticTests] DROP CONSTRAINT [' + @var2 + '];');
    ALTER TABLE [DiagnosticTests] DROP COLUMN [DurationMinutes];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DECLARE @var3 sysname;
    SELECT @var3 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DiagnosticTests]') AND [c].[name] = N'ImagingCategoryId');
    IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [DiagnosticTests] DROP CONSTRAINT [' + @var3 + '];');
    ALTER TABLE [DiagnosticTests] DROP COLUMN [ImagingCategoryId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    DECLARE @var4 sysname;
    SELECT @var4 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DiagnosticTests]') AND [c].[name] = N'PriorPreparationRequired');
    IF @var4 IS NOT NULL EXEC(N'ALTER TABLE [DiagnosticTests] DROP CONSTRAINT [' + @var4 + '];');
    ALTER TABLE [DiagnosticTests] DROP COLUMN [PriorPreparationRequired];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324093001_RemoveRadiologyModule'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260324093001_RemoveRadiologyModule', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324151535_AddLaboratoryItemsToInvoices'
)
BEGIN
    ALTER TABLE [LaboratoryOrderItems] ADD [BilledAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324151535_AddLaboratoryItemsToInvoices'
)
BEGIN
    ALTER TABLE [LaboratoryOrderItems] ADD [IsBilled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324151535_AddLaboratoryItemsToInvoices'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD [LaboratoryOrderItemId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324151535_AddLaboratoryItemsToInvoices'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_InvoiceItems_LaboratoryOrderItemId] ON [InvoiceItems] ([LaboratoryOrderItemId]) WHERE [LaboratoryOrderItemId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324151535_AddLaboratoryItemsToInvoices'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD CONSTRAINT [FK_InvoiceItems_LaboratoryOrderItems_LaboratoryOrderItemId] FOREIGN KEY ([LaboratoryOrderItemId]) REFERENCES [LaboratoryOrderItems] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324151535_AddLaboratoryItemsToInvoices'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260324151535_AddLaboratoryItemsToInvoices', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324155927_AddPrescriptionItemBilling'
)
BEGIN
    ALTER TABLE [PrescriptionItems] ADD [IsBilled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324155927_AddPrescriptionItemBilling'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD [PrescriptionItemId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324155927_AddPrescriptionItemBilling'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_InvoiceItems_PrescriptionItemId] ON [InvoiceItems] ([PrescriptionItemId]) WHERE [PrescriptionItemId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324155927_AddPrescriptionItemBilling'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD CONSTRAINT [FK_InvoiceItems_PrescriptionItems_PrescriptionItemId] FOREIGN KEY ([PrescriptionItemId]) REFERENCES [PrescriptionItems] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260324155927_AddPrescriptionItemBilling'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260324155927_AddPrescriptionItemBilling', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    ALTER TABLE [StockBatches] ADD [UnitCost] decimal(18,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD [LineCost] decimal(18,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD [UnitCost] decimal(18,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    CREATE TABLE [PharmacyPurchaseInvoices] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceNumber] nvarchar(max) NOT NULL,
        [InvoiceDate] datetime2 NOT NULL,
        [SupplierName] nvarchar(max) NULL,
        [SupplierReference] nvarchar(max) NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [PaidAmount] decimal(18,2) NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PharmacyPurchaseInvoices] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    CREATE TABLE [PharmacyPurchaseInvoiceItems] (
        [Id] int NOT NULL IDENTITY,
        [PharmacyPurchaseInvoiceId] int NOT NULL,
        [ProductId] int NOT NULL,
        [BatchNumber] nvarchar(max) NULL,
        [ExpiryDate] datetime2 NOT NULL,
        [Quantity] int NOT NULL,
        [UnitPurchasePrice] decimal(18,2) NOT NULL,
        [LineTotal] decimal(18,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PharmacyPurchaseInvoiceItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PharmacyPurchaseInvoiceItems_PharmacyPurchaseInvoices_PharmacyPurchaseInvoiceId] FOREIGN KEY ([PharmacyPurchaseInvoiceId]) REFERENCES [PharmacyPurchaseInvoices] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_PharmacyPurchaseInvoiceItems_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    CREATE INDEX [IX_PharmacyPurchaseInvoiceItems_PharmacyPurchaseInvoiceId] ON [PharmacyPurchaseInvoiceItems] ([PharmacyPurchaseInvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    CREATE INDEX [IX_PharmacyPurchaseInvoiceItems_ProductId] ON [PharmacyPurchaseInvoiceItems] ([ProductId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325102447_PharmacyCogsAndPurchases'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260325102447_PharmacyCogsAndPurchases', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325130057_DoctorVisitSettings'
)
BEGIN
    CREATE TABLE [DoctorVisitSettings] (
        [Id] int NOT NULL IDENTITY,
        [StaffMemberId] int NOT NULL,
        [MinVisitDurationMinutes] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DoctorVisitSettings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorVisitSettings_StaffMembers_StaffMemberId] FOREIGN KEY ([StaffMemberId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325130057_DoctorVisitSettings'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DoctorVisitSettings_StaffMemberId] ON [DoctorVisitSettings] ([StaffMemberId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325130057_DoctorVisitSettings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260325130057_DoctorVisitSettings', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325135057_DoctorWeeklyScheduleDays'
)
BEGIN
    CREATE TABLE [DoctorWeeklyScheduleDays] (
        [Id] int NOT NULL IDENTITY,
        [StaffMemberId] int NOT NULL,
        [DayOfWeek] int NOT NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DoctorWeeklyScheduleDays] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorWeeklyScheduleDays_StaffMembers_StaffMemberId] FOREIGN KEY ([StaffMemberId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325135057_DoctorWeeklyScheduleDays'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DoctorWeeklyScheduleDays_StaffMemberId_DayOfWeek] ON [DoctorWeeklyScheduleDays] ([StaffMemberId], [DayOfWeek]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260325135057_DoctorWeeklyScheduleDays'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260325135057_DoctorWeeklyScheduleDays', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [Visits] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [StockMovements] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    DECLARE @var5 sysname;
    SELECT @var5 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PharmacyPurchaseInvoices]') AND [c].[name] = N'SupplierReference');
    IF @var5 IS NOT NULL EXEC(N'ALTER TABLE [PharmacyPurchaseInvoices] DROP CONSTRAINT [' + @var5 + '];');
    ALTER TABLE [PharmacyPurchaseInvoices] ALTER COLUMN [SupplierReference] nvarchar(200) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    DECLARE @var6 sysname;
    SELECT @var6 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PharmacyPurchaseInvoices]') AND [c].[name] = N'SupplierName');
    IF @var6 IS NOT NULL EXEC(N'ALTER TABLE [PharmacyPurchaseInvoices] DROP CONSTRAINT [' + @var6 + '];');
    ALTER TABLE [PharmacyPurchaseInvoices] ALTER COLUMN [SupplierName] nvarchar(200) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    DECLARE @var7 sysname;
    SELECT @var7 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PharmacyPurchaseInvoices]') AND [c].[name] = N'InvoiceNumber');
    IF @var7 IS NOT NULL EXEC(N'ALTER TABLE [PharmacyPurchaseInvoices] DROP CONSTRAINT [' + @var7 + '];');
    ALTER TABLE [PharmacyPurchaseInvoices] ALTER COLUMN [InvoiceNumber] nvarchar(50) NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [PharmacyPurchaseInvoices] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [Payments] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [LaboratoryOrders] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [Invoices] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [InstallmentPlans] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [InstallmentItems] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    ALTER TABLE [Appointments] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE TABLE [StaffFacilityAssignments] (
        [Id] int NOT NULL IDENTITY,
        [StaffMemberId] int NOT NULL,
        [FacilityId] int NOT NULL,
        [DepartmentId] int NULL,
        [IsPrimary] bit NOT NULL,
        [FromDate] datetime2 NULL,
        [ToDate] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StaffFacilityAssignments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffFacilityAssignments_StaffMembers_StaffMemberId] FOREIGN KEY ([StaffMemberId]) REFERENCES [StaffMembers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN

    UPDATE a
    SET a.FacilityId = d.FacilityId
    FROM Appointments a
    INNER JOIN Departments d ON d.Id = a.DepartmentId
    WHERE a.FacilityId IS NULL AND a.DepartmentId IS NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN

    UPDATE v
    SET v.FacilityId = d.FacilityId
    FROM Visits v
    INNER JOIN StaffMembers s ON s.Id = v.DoctorId
    INNER JOIN Departments d ON d.Id = s.DepartmentId
    WHERE v.FacilityId IS NULL AND v.DoctorId IS NOT NULL AND s.DepartmentId IS NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN

    UPDATE i
    SET i.FacilityId = lo.FacilityId
    FROM Invoices i
    INNER JOIN InvoiceItems ii ON ii.InvoiceId = i.Id
    INNER JOIN LaboratoryOrderItems loi ON loi.Id = ii.LaboratoryOrderItemId
    INNER JOIN LaboratoryOrders lo ON lo.Id = loi.LaboratoryOrderId
    WHERE i.FacilityId IS NULL AND lo.FacilityId IS NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN

    UPDATE p SET p.FacilityId = i.FacilityId
    FROM Payments p
    INNER JOIN Invoices i ON i.Id = p.InvoiceId
    WHERE p.FacilityId IS NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN

    UPDATE ip SET ip.FacilityId = i.FacilityId
    FROM InstallmentPlans ip
    INNER JOIN Invoices i ON i.Id = ip.InvoiceId
    WHERE ip.FacilityId IS NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN

    UPDATE ii SET ii.FacilityId = ip.FacilityId
    FROM InstallmentItems ii
    INNER JOIN InstallmentPlans ip ON ip.Id = ii.InstallmentPlanId
    WHERE ii.FacilityId IS NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_Visits_FacilityId] ON [Visits] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_StockMovements_FacilityId] ON [StockMovements] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_PharmacyPurchaseInvoices_FacilityId] ON [PharmacyPurchaseInvoices] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PharmacyPurchaseInvoices_InvoiceNumber] ON [PharmacyPurchaseInvoices] ([InvoiceNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_Payments_FacilityId] ON [Payments] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_LaboratoryOrders_FacilityId] ON [LaboratoryOrders] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_Invoices_FacilityId] ON [Invoices] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_InstallmentPlans_FacilityId] ON [InstallmentPlans] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_InstallmentItems_FacilityId] ON [InstallmentItems] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE INDEX [IX_Appointments_FacilityId] ON [Appointments] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StaffFacilityAssignments_StaffMemberId_FacilityId] ON [StaffFacilityAssignments] ([StaffMemberId], [FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326131130_AddMultiFacilitySupport'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260326131130_AddMultiFacilitySupport', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326135204_AddFacilityParentHierarchy'
)
BEGIN
    ALTER TABLE [Facilities] ADD [ParentId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326135204_AddFacilityParentHierarchy'
)
BEGIN
    CREATE INDEX [IX_Facilities_ParentId] ON [Facilities] ([ParentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326135204_AddFacilityParentHierarchy'
)
BEGIN
    ALTER TABLE [Facilities] ADD CONSTRAINT [FK_Facilities_Facilities_ParentId] FOREIGN KEY ([ParentId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326135204_AddFacilityParentHierarchy'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260326135204_AddFacilityParentHierarchy', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN
    CREATE TABLE [Hospitals] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Code] nvarchar(50) NULL,
        [Address] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Hospitals] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Hospitals_Code] ON [Hospitals] ([Code]) WHERE [Code] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN

    IF NOT EXISTS (SELECT 1 FROM Hospitals WHERE Code = 'DEFAULT-HOSP')
    BEGIN
        INSERT INTO Hospitals (Name, Code, Address, CreatedAt, CreatedBy, IsDeleted)
        VALUES ('Default Hospital', 'DEFAULT-HOSP', 'Main', SYSUTCDATETIME(), 'migration', 0);
    END

END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN
    ALTER TABLE [Facilities] ADD [HospitalId] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN

    DECLARE @defaultHospitalId INT = (SELECT TOP 1 Id FROM Hospitals WHERE Code = 'DEFAULT-HOSP');
    UPDATE Facilities SET HospitalId = @defaultHospitalId WHERE HospitalId = 0;

END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [HospitalId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN
    CREATE INDEX [IX_Facilities_HospitalId] ON [Facilities] ([HospitalId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN
    ALTER TABLE [Facilities] ADD CONSTRAINT [FK_Facilities_Hospitals_HospitalId] FOREIGN KEY ([HospitalId]) REFERENCES [Hospitals] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN

    DECLARE @defaultHospitalId2 INT = (SELECT TOP 1 Id FROM Hospitals WHERE Code = 'DEFAULT-HOSP');
    UPDATE U
    SET U.HospitalId = @defaultHospitalId2
    FROM AspNetUsers U
    WHERE U.HospitalId IS NULL
      AND EXISTS (
          SELECT 1
          FROM AspNetUserRoles UR
          INNER JOIN AspNetRoles R ON R.Id = UR.RoleId
          WHERE UR.UserId = U.Id
            AND R.Name <> 'SuperAdmin'
      );

END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260326154050_AddHospitalTenantScope'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260326154050_AddHospitalTenantScope', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260327083450_AddUserFacilityScope'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260327083450_AddUserFacilityScope'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260327083450_AddUserFacilityScope', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    DROP INDEX [IX_Visits_PatientId] ON [Visits];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    DECLARE @var8 sysname;
    SELECT @var8 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Visits]') AND [c].[name] = N'Diagnosis');
    IF @var8 IS NOT NULL EXEC(N'ALTER TABLE [Visits] DROP CONSTRAINT [' + @var8 + '];');
    ALTER TABLE [Visits] ALTER COLUMN [Diagnosis] nvarchar(2000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    DECLARE @var9 sysname;
    SELECT @var9 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Visits]') AND [c].[name] = N'ChiefComplaint');
    IF @var9 IS NOT NULL EXEC(N'ALTER TABLE [Visits] DROP CONSTRAINT [' + @var9 + '];');
    ALTER TABLE [Visits] ALTER COLUMN [ChiefComplaint] nvarchar(2000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Visits] ADD [ClinicalDataJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Visits] ADD [VisitFormTemplate] nvarchar(32) NOT NULL DEFAULT N'GENERAL';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Patients] ADD [ParentGuardianName] nvarchar(200) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Patients] ADD [PediatricGjtl] decimal(9,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Patients] ADD [PediatricMtl] decimal(9,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Patients] ADD [PediatricPkl] decimal(9,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Patients] ADD [PriorAbortion] bit NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    ALTER TABLE [Patients] ADD [PriorLiveBirth] bit NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    CREATE INDEX [IX_Visits_DoctorId_VisitDate] ON [Visits] ([DoctorId], [VisitDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    CREATE INDEX [IX_Visits_PatientId_VisitDate] ON [Visits] ([PatientId], [VisitDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    CREATE INDEX [IX_Visits_VisitFormTemplate] ON [Visits] ([VisitFormTemplate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260406211644_VisitDepartmentClinicalData'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260406211644_VisitDepartmentClinicalData', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    DROP INDEX [IX_Visits_FacilityId] ON [Visits];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    DROP INDEX [IX_StockBatches_ProductId] ON [StockBatches];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    ALTER TABLE [StockBatches] ADD [RowVersion] rowversion NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    ALTER TABLE [Payments] ADD [CashRegisterSessionId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    ALTER TABLE [Invoices] ADD [RowVersion] rowversion NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    ALTER TABLE [InstallmentItems] ADD [RowVersion] rowversion NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE TABLE [CashRegisterSessions] (
        [Id] int NOT NULL IDENTITY,
        [FacilityId] int NULL,
        [OpenedByUserId] int NOT NULL,
        [OpenedByName] nvarchar(256) NOT NULL,
        [OpenedAt] datetime2 NOT NULL,
        [OpeningBalance] decimal(18,2) NOT NULL,
        [OpeningNotes] nvarchar(1000) NULL,
        [ClosedByUserId] int NULL,
        [ClosedByName] nvarchar(256) NULL,
        [ClosedAt] datetime2 NULL,
        [ExpectedCash] decimal(18,2) NULL,
        [CountedCash] decimal(18,2) NULL,
        [Difference] decimal(18,2) NULL,
        [TotalCollected] decimal(18,2) NULL,
        [ClosingNotes] nvarchar(1000) NULL,
        [Status] int NOT NULL,
        [RowVersion] rowversion NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_CashRegisterSessions] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Visits_FacilityId_VisitDate] ON [Visits] ([FacilityId], [VisitDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_StockBatches_ProductId_ExpiryDate] ON [StockBatches] ([ProductId], [ExpiryDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Payments_CashRegisterSessionId] ON [Payments] ([CashRegisterSessionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Payments_PaymentDate] ON [Payments] ([PaymentDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Patients_FullName] ON [Patients] ([FullName]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Patients_Phone] ON [Patients] ([Phone]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Invoices_PatientId_InvoiceDate] ON [Invoices] ([PatientId], [InvoiceDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Invoices_Status_InvoiceDate] ON [Invoices] ([Status], [InvoiceDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Appointments_DoctorId_ScheduledStart] ON [Appointments] ([DoctorId], [ScheduledStart]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_CashRegisterSessions_FacilityId_OpenedAt] ON [CashRegisterSessions] ([FacilityId], [OpenedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    CREATE INDEX [IX_CashRegisterSessions_OpenedByUserId_Status] ON [CashRegisterSessions] ([OpenedByUserId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_CashRegisterSessions_CashRegisterSessionId] FOREIGN KEY ([CashRegisterSessionId]) REFERENCES [CashRegisterSessions] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171241_CashRegisterConcurrencyAndIndexes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130171241_CashRegisterConcurrencyAndIndexes', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN
    DROP INDEX [IX_Patients_MedicalRecordNumber] ON [Patients];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN
    ALTER TABLE [Patients] ADD [HospitalId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN

    UPDATE p SET p.HospitalId = src.HospitalId
    FROM Patients p
    CROSS APPLY (
        SELECT TOP 1 f.HospitalId
        FROM (
            SELECT v.FacilityId, v.VisitDate AS At FROM Visits v WHERE v.PatientId = p.Id AND v.FacilityId IS NOT NULL
            UNION ALL
            SELECT a.FacilityId, a.ScheduledStart FROM Appointments a WHERE a.PatientId = p.Id AND a.FacilityId IS NOT NULL
            UNION ALL
            SELECT i.FacilityId, i.InvoiceDate FROM Invoices i WHERE i.PatientId = p.Id AND i.FacilityId IS NOT NULL
            UNION ALL
            SELECT l.FacilityId, l.OrderedAt FROM LaboratoryOrders l WHERE l.PatientId = p.Id AND l.FacilityId IS NOT NULL
        ) seen
        JOIN Facilities f ON f.Id = seen.FacilityId
        ORDER BY seen.At DESC
    ) src
    WHERE p.HospitalId IS NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN

    IF (SELECT COUNT(*) FROM Hospitals WHERE IsDeleted = 0) = 1
        UPDATE Patients SET HospitalId = (SELECT TOP 1 Id FROM Hospitals WHERE IsDeleted = 0)
        WHERE HospitalId IS NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN

    UPDATE u SET u.HospitalId = f.HospitalId
    FROM AspNetUsers u JOIN Facilities f ON f.Id = u.FacilityId
    WHERE u.HospitalId IS NULL;

    IF (SELECT COUNT(*) FROM Hospitals WHERE IsDeleted = 0) = 1
        UPDATE u SET u.HospitalId = (SELECT TOP 1 Id FROM Hospitals WHERE IsDeleted = 0)
        FROM AspNetUsers u
        WHERE u.HospitalId IS NULL
          AND NOT EXISTS (
              SELECT 1 FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id = ur.RoleId
              WHERE ur.UserId = u.Id AND r.NormalizedName = 'SUPERADMIN');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Patients_HospitalId_MedicalRecordNumber] ON [Patients] ([HospitalId], [MedicalRecordNumber]) WHERE [HospitalId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN
    CREATE INDEX [IX_Patients_MedicalRecordNumber] ON [Patients] ([MedicalRecordNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN
    ALTER TABLE [Patients] ADD CONSTRAINT [FK_Patients_Hospitals_HospitalId] FOREIGN KEY ([HospitalId]) REFERENCES [Hospitals] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130172610_PatientHospitalScope'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130172610_PatientHospitalScope', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130173438_QueueTickets'
)
BEGIN
    CREATE TABLE [QueueTickets] (
        [Id] int NOT NULL IDENTITY,
        [FacilityId] int NULL,
        [PatientId] int NOT NULL,
        [DepartmentId] int NULL,
        [DoctorId] int NULL,
        [AppointmentId] int NULL,
        [ServiceDate] date NOT NULL,
        [Prefix] nvarchar(5) NOT NULL,
        [Number] int NOT NULL,
        [Priority] int NOT NULL,
        [Status] int NOT NULL,
        [CheckedInAt] datetime2 NOT NULL,
        [CalledAt] datetime2 NULL,
        [ServiceStartedAt] datetime2 NULL,
        [CompletedAt] datetime2 NULL,
        [CallCount] int NOT NULL,
        [Room] nvarchar(50) NULL,
        [CalledByName] nvarchar(256) NULL,
        [Notes] nvarchar(500) NULL,
        [RowVersion] rowversion NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_QueueTickets] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_QueueTickets_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130173438_QueueTickets'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_QueueTickets_FacilityId_ServiceDate_Prefix_Number] ON [QueueTickets] ([FacilityId], [ServiceDate], [Prefix], [Number]) WHERE [FacilityId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130173438_QueueTickets'
)
BEGIN
    CREATE INDEX [IX_QueueTickets_FacilityId_ServiceDate_Status] ON [QueueTickets] ([FacilityId], [ServiceDate], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130173438_QueueTickets'
)
BEGIN
    CREATE INDEX [IX_QueueTickets_PatientId] ON [QueueTickets] ([PatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130173438_QueueTickets'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130173438_QueueTickets', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130174805_RemindersAndReorderLevel'
)
BEGIN
    ALTER TABLE [Products] ADD [ReorderLevel] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130174805_RemindersAndReorderLevel'
)
BEGIN
    CREATE TABLE [OutboundMessages] (
        [Id] int NOT NULL IDENTITY,
        [Channel] int NOT NULL,
        [Recipient] nvarchar(256) NOT NULL,
        [Subject] nvarchar(300) NOT NULL,
        [Body] nvarchar(4000) NOT NULL,
        [Kind] nvarchar(64) NOT NULL,
        [RelatedId] int NULL,
        [PatientId] int NULL,
        [Status] int NOT NULL,
        [Attempts] int NOT NULL,
        [LastError] nvarchar(1000) NULL,
        [SentAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_OutboundMessages] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130174805_RemindersAndReorderLevel'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_OutboundMessages_Kind_RelatedId_Channel] ON [OutboundMessages] ([Kind], [RelatedId], [Channel]) WHERE [RelatedId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130174805_RemindersAndReorderLevel'
)
BEGIN
    CREATE INDEX [IX_OutboundMessages_Status_Id] ON [OutboundMessages] ([Status], [Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130174805_RemindersAndReorderLevel'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130174805_RemindersAndReorderLevel', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE TABLE [Admissions] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [FacilityId] int NOT NULL,
        [WardId] int NOT NULL,
        [BedId] int NOT NULL,
        [AttendingDoctorId] int NULL,
        [AdmittedAt] datetime2 NOT NULL,
        [AdmissionReason] nvarchar(1000) NULL,
        [AdmittingDiagnosis] nvarchar(1000) NULL,
        [Status] int NOT NULL,
        [DischargedAt] datetime2 NULL,
        [Disposition] int NULL,
        [DischargeSummary] nvarchar(4000) NULL,
        [StayInvoiceId] int NULL,
        [RowVersion] rowversion NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Admissions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Admissions_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE TABLE [VitalSigns] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [VisitId] int NULL,
        [AdmissionId] int NULL,
        [RecordedAt] datetime2 NOT NULL,
        [RecordedByName] nvarchar(256) NULL,
        [RespiratoryRate] int NULL,
        [SpO2] int NULL,
        [OnSupplementalOxygen] bit NOT NULL,
        [Temperature] decimal(4,1) NULL,
        [SystolicBp] int NULL,
        [DiastolicBp] int NULL,
        [HeartRate] int NULL,
        [Consciousness] int NOT NULL,
        [WeightKg] decimal(6,2) NULL,
        [HeightCm] decimal(5,1) NULL,
        [PainScore] int NULL,
        [BloodGlucose] decimal(5,1) NULL,
        [Notes] nvarchar(1000) NULL,
        [News2Score] int NULL,
        [News2Risk] int NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_VitalSigns] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_VitalSigns_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE TABLE [Wards] (
        [Id] int NOT NULL IDENTITY,
        [FacilityId] int NOT NULL,
        [DepartmentId] int NULL,
        [Name] nvarchar(150) NOT NULL,
        [Code] nvarchar(20) NULL,
        [Floor] nvarchar(20) NULL,
        [DailyRate] decimal(18,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Wards] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE TABLE [BedMovements] (
        [Id] int NOT NULL IDENTITY,
        [AdmissionId] int NOT NULL,
        [FromBedId] int NULL,
        [ToBedId] int NOT NULL,
        [MovedAt] datetime2 NOT NULL,
        [Reason] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_BedMovements] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_BedMovements_Admissions_AdmissionId] FOREIGN KEY ([AdmissionId]) REFERENCES [Admissions] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE TABLE [Beds] (
        [Id] int NOT NULL IDENTITY,
        [WardId] int NOT NULL,
        [Code] nvarchar(30) NOT NULL,
        [Status] int NOT NULL,
        [IsActive] bit NOT NULL,
        [RowVersion] rowversion NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Beds] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Beds_Wards_WardId] FOREIGN KEY ([WardId]) REFERENCES [Wards] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE INDEX [IX_Admissions_PatientId_Status] ON [Admissions] ([PatientId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE INDEX [IX_Admissions_WardId_Status] ON [Admissions] ([WardId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Admissions_ActiveBed] ON [Admissions] ([BedId]) WHERE [Status] = 0 AND [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE INDEX [IX_BedMovements_AdmissionId] ON [BedMovements] ([AdmissionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Beds_WardId_Code] ON [Beds] ([WardId], [Code]) WHERE [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE INDEX [IX_VitalSigns_AdmissionId] ON [VitalSigns] ([AdmissionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE INDEX [IX_VitalSigns_PatientId_RecordedAt] ON [VitalSigns] ([PatientId], [RecordedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    CREATE INDEX [IX_Wards_FacilityId] ON [Wards] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130204340_InpatientAndVitalSigns'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130204340_InpatientAndVitalSigns', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    ALTER TABLE [Visits] ADD [DiagnosisCode] nvarchar(10) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    ALTER TABLE [Admissions] ADD [AdmittingDiagnosisCode] nvarchar(10) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    ALTER TABLE [Admissions] ADD [DischargeDiagnosis] nvarchar(1000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    ALTER TABLE [Admissions] ADD [DischargeDiagnosisCode] nvarchar(10) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    ALTER TABLE [Admissions] ADD [FollowUpInstructions] nvarchar(2000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE TABLE [Icd10Codes] (
        [Code] nvarchar(10) NOT NULL,
        [Title] nvarchar(300) NOT NULL,
        [LocalTitle] nvarchar(300) NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Icd10Codes] PRIMARY KEY ([Code])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE TABLE [MedicationOrders] (
        [Id] int NOT NULL IDENTITY,
        [AdmissionId] int NOT NULL,
        [ProductId] int NULL,
        [DrugName] nvarchar(200) NOT NULL,
        [Dose] nvarchar(100) NOT NULL,
        [Route] int NOT NULL,
        [ScheduleTimes] nvarchar(100) NULL,
        [IsPrn] bit NOT NULL,
        [Instructions] nvarchar(500) NULL,
        [StartAt] datetime2 NOT NULL,
        [EndAt] datetime2 NULL,
        [Status] int NOT NULL,
        [OrderedByDoctorId] int NULL,
        [OrderedByName] nvarchar(256) NULL,
        [StoppedAt] datetime2 NULL,
        [StoppedByName] nvarchar(256) NULL,
        [StopReason] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_MedicationOrders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MedicationOrders_Admissions_AdmissionId] FOREIGN KEY ([AdmissionId]) REFERENCES [Admissions] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE TABLE [NursingNotes] (
        [Id] int NOT NULL IDENTITY,
        [AdmissionId] int NOT NULL,
        [WrittenAt] datetime2 NOT NULL,
        [AuthorName] nvarchar(256) NULL,
        [Category] int NOT NULL,
        [Text] nvarchar(4000) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_NursingNotes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NursingNotes_Admissions_AdmissionId] FOREIGN KEY ([AdmissionId]) REFERENCES [Admissions] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE TABLE [MedicationAdministrations] (
        [Id] int NOT NULL IDENTITY,
        [MedicationOrderId] int NOT NULL,
        [ScheduledFor] datetime2 NULL,
        [RecordedAt] datetime2 NOT NULL,
        [Status] int NOT NULL,
        [RecordedByName] nvarchar(256) NULL,
        [Notes] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_MedicationAdministrations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MedicationAdministrations_MedicationOrders_MedicationOrderId] FOREIGN KEY ([MedicationOrderId]) REFERENCES [MedicationOrders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE INDEX [IX_Visits_DiagnosisCode] ON [Visits] ([DiagnosisCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE INDEX [IX_Icd10Codes_Title] ON [Icd10Codes] ([Title]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_MedicationAdministrations_MedicationOrderId_ScheduledFor] ON [MedicationAdministrations] ([MedicationOrderId], [ScheduledFor]) WHERE [ScheduledFor] IS NOT NULL AND [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE INDEX [IX_MedicationOrders_AdmissionId_Status] ON [MedicationOrders] ([AdmissionId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    CREATE INDEX [IX_NursingNotes_AdmissionId_WrittenAt] ON [NursingNotes] ([AdmissionId], [WrittenAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130213550_Icd10AndInpatientCare'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130213550_Icd10AndInpatientCare', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    ALTER TABLE [Payments] ADD [InsuranceClaimId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    ALTER TABLE [Invoices] ADD [InsurerAmount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    ALTER TABLE [Invoices] ADD [PatientInsuranceId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE TABLE [InsuranceClaims] (
        [Id] int NOT NULL IDENTITY,
        [ClaimNumber] nvarchar(30) NOT NULL,
        [InvoiceId] int NOT NULL,
        [PatientId] int NOT NULL,
        [PatientInsuranceId] int NOT NULL,
        [InsurerId] int NOT NULL,
        [ClaimedAmount] decimal(18,2) NOT NULL,
        [ApprovedAmount] decimal(18,2) NULL,
        [PaidAmount] decimal(18,2) NOT NULL,
        [Status] int NOT NULL,
        [SubmittedAt] datetime2 NULL,
        [DecidedAt] datetime2 NULL,
        [PaidAt] datetime2 NULL,
        [DecisionNote] nvarchar(500) NULL,
        [RowVersion] rowversion NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_InsuranceClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InsuranceClaims_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE TABLE [Insurers] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [Name] nvarchar(200) NOT NULL,
        [Code] nvarchar(30) NULL,
        [Phone] nvarchar(50) NULL,
        [Email] nvarchar(200) NULL,
        [PaymentTermsDays] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Insurers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE TABLE [InsurancePlans] (
        [Id] int NOT NULL IDENTITY,
        [InsurerId] int NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [ServicesCoveragePercent] decimal(5,2) NOT NULL,
        [LaboratoryCoveragePercent] decimal(5,2) NOT NULL,
        [PharmacyCoveragePercent] decimal(5,2) NOT NULL,
        [CopayPerInvoice] decimal(18,2) NOT NULL,
        [AnnualLimit] decimal(18,2) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_InsurancePlans] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InsurancePlans_Insurers_InsurerId] FOREIGN KEY ([InsurerId]) REFERENCES [Insurers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE TABLE [PatientInsurances] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [InsurancePlanId] int NOT NULL,
        [PolicyNumber] nvarchar(60) NOT NULL,
        [HolderName] nvarchar(200) NULL,
        [ValidFrom] date NOT NULL,
        [ValidTo] date NULL,
        [IsPrimary] bit NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PatientInsurances] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PatientInsurances_InsurancePlans_InsurancePlanId] FOREIGN KEY ([InsurancePlanId]) REFERENCES [InsurancePlans] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PatientInsurances_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE INDEX [IX_Invoices_PatientInsuranceId] ON [Invoices] ([PatientInsuranceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InsuranceClaims_ClaimNumber] ON [InsuranceClaims] ([ClaimNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE INDEX [IX_InsuranceClaims_InsurerId_Status] ON [InsuranceClaims] ([InsurerId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE INDEX [IX_InsuranceClaims_InvoiceId] ON [InsuranceClaims] ([InvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE INDEX [IX_InsurancePlans_InsurerId] ON [InsurancePlans] ([InsurerId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE INDEX [IX_Insurers_HospitalId] ON [Insurers] ([HospitalId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE INDEX [IX_PatientInsurances_InsurancePlanId] ON [PatientInsurances] ([InsurancePlanId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    CREATE INDEX [IX_PatientInsurances_PatientId_IsActive] ON [PatientInsurances] ([PatientId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130220528_HealthInsurance'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130220528_HealthInsurance', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    DECLARE @var10 sysname;
    SELECT @var10 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[StockBatches]') AND [c].[name] = N'UnitCost');
    IF @var10 IS NOT NULL EXEC(N'ALTER TABLE [StockBatches] DROP CONSTRAINT [' + @var10 + '];');
    ALTER TABLE [StockBatches] ALTER COLUMN [UnitCost] decimal(18,4) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    ALTER TABLE [PharmacyPurchaseInvoices] ADD [PurchaseOrderId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    ALTER TABLE [PharmacyPurchaseInvoices] ADD [SupplierId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE TABLE [Suppliers] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [Name] nvarchar(200) NOT NULL,
        [Code] nvarchar(30) NULL,
        [ContactPerson] nvarchar(150) NULL,
        [Phone] nvarchar(50) NULL,
        [Email] nvarchar(200) NULL,
        [Address] nvarchar(300) NULL,
        [LeadTimeDays] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Suppliers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE TABLE [PurchaseOrders] (
        [Id] int NOT NULL IDENTITY,
        [OrderNumber] nvarchar(30) NOT NULL,
        [FacilityId] int NOT NULL,
        [SupplierId] int NOT NULL,
        [Status] int NOT NULL,
        [OrderedAt] datetime2 NULL,
        [ExpectedAt] date NULL,
        [ReceivedAt] datetime2 NULL,
        [Notes] nvarchar(1000) NULL,
        [CreatedByName] nvarchar(256) NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [RowVersion] rowversion NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PurchaseOrders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PurchaseOrders_Suppliers_SupplierId] FOREIGN KEY ([SupplierId]) REFERENCES [Suppliers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE TABLE [PurchaseOrderLines] (
        [Id] int NOT NULL IDENTITY,
        [PurchaseOrderId] int NOT NULL,
        [ProductId] int NOT NULL,
        [QuantityOrdered] int NOT NULL,
        [QuantityReceived] int NOT NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [LineTotal] decimal(18,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PurchaseOrderLines] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PurchaseOrderLines_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PurchaseOrderLines_PurchaseOrders_PurchaseOrderId] FOREIGN KEY ([PurchaseOrderId]) REFERENCES [PurchaseOrders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE INDEX [IX_PurchaseOrderLines_ProductId] ON [PurchaseOrderLines] ([ProductId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE INDEX [IX_PurchaseOrderLines_PurchaseOrderId] ON [PurchaseOrderLines] ([PurchaseOrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE INDEX [IX_PurchaseOrders_FacilityId_Status] ON [PurchaseOrders] ([FacilityId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PurchaseOrders_OrderNumber] ON [PurchaseOrders] ([OrderNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE INDEX [IX_PurchaseOrders_SupplierId] ON [PurchaseOrders] ([SupplierId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    CREATE INDEX [IX_Suppliers_HospitalId] ON [Suppliers] ([HospitalId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130223517_PharmacyProcurement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130223517_PharmacyProcurement', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201000521_PatientPortal'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [PatientId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201000521_PatientPortal'
)
BEGIN
    CREATE TABLE [PatientPortalInvitations] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [CodeHash] nvarchar(64) NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [UsedAt] datetime2 NULL,
        [RevokedAt] datetime2 NULL,
        [FailedAttempts] int NOT NULL,
        [CreatedByName] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PatientPortalInvitations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PatientPortalInvitations_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201000521_PatientPortal'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_AspNetUsers_PatientId] ON [AspNetUsers] ([PatientId]) WHERE [PatientId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201000521_PatientPortal'
)
BEGIN
    CREATE INDEX [IX_PatientPortalInvitations_CodeHash] ON [PatientPortalInvitations] ([CodeHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201000521_PatientPortal'
)
BEGIN
    CREATE INDEX [IX_PatientPortalInvitations_PatientId_ExpiresAt] ON [PatientPortalInvitations] ([PatientId], [ExpiresAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201000521_PatientPortal'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD CONSTRAINT [FK_AspNetUsers_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201000521_PatientPortal'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261201000521_PatientPortal', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [BankAccount] nvarchar(50) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [BankName] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [BrandColor] nvarchar(7) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [BusinessNumber] nvarchar(50) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [City] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [DocumentFooter] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [Email] nvarchar(200) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [LegalName] nvarchar(200) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [Logo] varbinary(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [LogoContentType] nvarchar(50) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [Phone] nvarchar(50) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [TaxNumber] nvarchar(50) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [Website] nvarchar(200) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203223850_HospitalSettings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203223850_HospitalSettings', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    CREATE TABLE [MedicalCertificates] (
        [Id] int NOT NULL IDENTITY,
        [Number] nvarchar(30) NOT NULL,
        [PatientId] int NOT NULL,
        [VisitId] int NULL,
        [DoctorId] int NOT NULL,
        [Type] int NOT NULL,
        [IssuedAt] datetime2 NOT NULL,
        [ValidFrom] datetime2 NOT NULL,
        [ValidTo] datetime2 NULL,
        [DiagnosisCode] nvarchar(10) NULL,
        [Diagnosis] nvarchar(500) NULL,
        [ShowDiagnosis] bit NOT NULL,
        [Recommendation] nvarchar(1000) NULL,
        [Status] int NOT NULL,
        [CancelReason] nvarchar(500) NULL,
        [VerificationCode] nvarchar(20) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_MedicalCertificates] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MedicalCertificates_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    CREATE TABLE [Referrals] (
        [Id] int NOT NULL IDENTITY,
        [Number] nvarchar(30) NOT NULL,
        [PatientId] int NOT NULL,
        [VisitId] int NULL,
        [DoctorId] int NOT NULL,
        [ToSpecialty] nvarchar(200) NOT NULL,
        [ToInstitution] nvarchar(300) NULL,
        [ToDoctor] nvarchar(200) NULL,
        [Urgency] int NOT NULL,
        [Reason] nvarchar(2000) NOT NULL,
        [ClinicalSummary] nvarchar(4000) NULL,
        [DiagnosisCode] nvarchar(10) NULL,
        [Diagnosis] nvarchar(500) NULL,
        [IssuedAt] datetime2 NOT NULL,
        [Status] int NOT NULL,
        [StatusChangedAt] datetime2 NULL,
        [StatusNote] nvarchar(1000) NULL,
        [VerificationCode] nvarchar(20) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Referrals] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Referrals_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    CREATE INDEX [IX_MedicalCertificates_PatientId_IssuedAt] ON [MedicalCertificates] ([PatientId], [IssuedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_MedicalCertificates_VerificationCode] ON [MedicalCertificates] ([VerificationCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    CREATE INDEX [IX_Referrals_PatientId_IssuedAt] ON [Referrals] ([PatientId], [IssuedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    CREATE INDEX [IX_Referrals_Status_IssuedAt] ON [Referrals] ([Status], [IssuedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Referrals_VerificationCode] ON [Referrals] ([VerificationCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205194647_ClinicalDocuments'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261205194647_ClinicalDocuments', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205202312_PatientAllergies'
)
BEGIN
    ALTER TABLE [Prescriptions] ADD [AllergyOverrideReason] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205202312_PatientAllergies'
)
BEGIN
    CREATE TABLE [PatientAllergies] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [Substance] nvarchar(200) NOT NULL,
        [Category] int NOT NULL,
        [Severity] int NOT NULL,
        [Reaction] nvarchar(500) NULL,
        [Notes] nvarchar(1000) NULL,
        [IsActive] bit NOT NULL,
        [RecordedAt] datetime2 NOT NULL,
        [RecordedByName] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PatientAllergies] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PatientAllergies_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205202312_PatientAllergies'
)
BEGIN
    CREATE INDEX [IX_PatientAllergies_PatientId_IsActive] ON [PatientAllergies] ([PatientId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205202312_PatientAllergies'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261205202312_PatientAllergies', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206020429_PatientDuplicates'
)
BEGIN
    CREATE TABLE [PatientDuplicateDismissals] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [PatientIdA] int NOT NULL,
        [PatientIdB] int NOT NULL,
        [DismissedBy] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PatientDuplicateDismissals] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206020429_PatientDuplicates'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PatientDuplicateDismissals_PatientIdA_PatientIdB] ON [PatientDuplicateDismissals] ([PatientIdA], [PatientIdB]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206020429_PatientDuplicates'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206020429_PatientDuplicates', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206093204_Triage'
)
BEGIN
    ALTER TABLE [QueueTickets] ADD [TriageLevel] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206093204_Triage'
)
BEGIN
    ALTER TABLE [QueueTickets] ADD [TriagedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206093204_Triage'
)
BEGIN
    CREATE TABLE [TriageAssessments] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [QueueTicketId] int NULL,
        [VitalSignsId] int NULL,
        [AssessedAt] datetime2 NOT NULL,
        [AssessedByName] nvarchar(256) NULL,
        [ChiefComplaint] nvarchar(500) NOT NULL,
        [Signs] nvarchar(1000) NULL,
        [SuggestedLevel] int NOT NULL,
        [Level] int NOT NULL,
        [OverrideReason] nvarchar(500) NULL,
        [Notes] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_TriageAssessments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TriageAssessments_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206093204_Triage'
)
BEGIN
    CREATE INDEX [IX_TriageAssessments_PatientId_AssessedAt] ON [TriageAssessments] ([PatientId], [AssessedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206093204_Triage'
)
BEGIN
    CREATE INDEX [IX_TriageAssessments_QueueTicketId] ON [TriageAssessments] ([QueueTicketId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206093204_Triage'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206093204_Triage', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206094504_CreditNotes'
)
BEGIN
    ALTER TABLE [Invoices] ADD [CreditedAmount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206094504_CreditNotes'
)
BEGIN
    CREATE TABLE [CreditNotes] (
        [Id] int NOT NULL IDENTITY,
        [Number] nvarchar(30) NOT NULL,
        [InvoiceId] int NOT NULL,
        [PatientId] int NOT NULL,
        [FacilityId] int NULL,
        [IssuedAt] datetime2 NOT NULL,
        [IssuedByName] nvarchar(256) NULL,
        [Reason] nvarchar(500) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [RefundAmount] decimal(18,2) NOT NULL,
        [RefundMethod] nvarchar(50) NULL,
        [RefundPaymentId] int NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_CreditNotes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CreditNotes_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206094504_CreditNotes'
)
BEGIN
    CREATE TABLE [CreditNoteLines] (
        [Id] int NOT NULL IDENTITY,
        [CreditNoteId] int NOT NULL,
        [InvoiceItemId] int NULL,
        [Description] nvarchar(300) NOT NULL,
        [Quantity] decimal(18,3) NOT NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [LineTotal] decimal(18,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_CreditNoteLines] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CreditNoteLines_CreditNotes_CreditNoteId] FOREIGN KEY ([CreditNoteId]) REFERENCES [CreditNotes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206094504_CreditNotes'
)
BEGIN
    CREATE INDEX [IX_CreditNoteLines_CreditNoteId] ON [CreditNoteLines] ([CreditNoteId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206094504_CreditNotes'
)
BEGIN
    CREATE INDEX [IX_CreditNotes_InvoiceId] ON [CreditNotes] ([InvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206094504_CreditNotes'
)
BEGIN
    CREATE INDEX [IX_CreditNotes_Number] ON [CreditNotes] ([Number]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206094504_CreditNotes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206094504_CreditNotes', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206100802_LabBarcodes'
)
BEGIN
    ALTER TABLE [LaboratorySamples] ADD [ReceivedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206100802_LabBarcodes'
)
BEGIN
    ALTER TABLE [LaboratorySamples] ADD [ReceivedByName] nvarchar(256) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206100802_LabBarcodes'
)
BEGIN
    ALTER TABLE [LaboratorySamples] ADD [RejectedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206100802_LabBarcodes'
)
BEGIN
    ALTER TABLE [LaboratorySamples] ADD [RejectionReason] nvarchar(300) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206100802_LabBarcodes'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [SampleType] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206100802_LabBarcodes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206100802_LabBarcodes', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206103307_FacilityStock'
)
BEGIN
    ALTER TABLE [StockBatches] ADD [FacilityId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206103307_FacilityStock'
)
BEGIN
    CREATE INDEX [IX_StockBatches_FacilityId_ProductId] ON [StockBatches] ([FacilityId], [ProductId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206103307_FacilityStock'
)
BEGIN
    ALTER TABLE [StockBatches] ADD CONSTRAINT [FK_StockBatches_Facilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [Facilities] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206103307_FacilityStock'
)
BEGIN

    UPDATE b SET FacilityId = m.FacilityId
    FROM StockBatches b
    CROSS APPLY (SELECT TOP 1 sm.FacilityId FROM StockMovements sm
                 JOIN Facilities f ON f.Id = sm.FacilityId
                 WHERE sm.StockBatchId = b.Id AND sm.FacilityId IS NOT NULL ORDER BY sm.Id) m
    WHERE b.FacilityId IS NULL;

    IF (SELECT COUNT(DISTINCT HospitalId) FROM Facilities WHERE IsDeleted = 0) = 1
        UPDATE StockBatches
        SET FacilityId = (SELECT TOP 1 Id FROM Facilities WHERE IsDeleted = 0 ORDER BY CASE WHEN ParentId IS NULL THEN 0 ELSE 1 END, Id)
        WHERE FacilityId IS NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206103307_FacilityStock'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206103307_FacilityStock', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206105614_RolePermissions'
)
BEGIN
    CREATE TABLE [RolePermissionOverrides] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [Role] nvarchar(50) NOT NULL,
        [Permission] nvarchar(80) NOT NULL,
        [Granted] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_RolePermissionOverrides] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206105614_RolePermissions'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RolePermissionOverrides_HospitalId_Role_Permission] ON [RolePermissionOverrides] ([HospitalId], [Role], [Permission]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206105614_RolePermissions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206105614_RolePermissions', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [CriticalHigh] decimal(18,4) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    ALTER TABLE [DiagnosticTests] ADD [CriticalLow] decimal(18,4) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    CREATE TABLE [LabCriticalAlerts] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [LaboratoryOrderId] int NOT NULL,
        [LaboratoryResultId] int NOT NULL,
        [DoctorId] int NULL,
        [TestName] nvarchar(200) NOT NULL,
        [Value] nvarchar(500) NOT NULL,
        [Unit] nvarchar(50) NULL,
        [ReferenceRange] nvarchar(200) NULL,
        [RaisedAt] datetime2 NOT NULL,
        [AcknowledgedAt] datetime2 NULL,
        [AcknowledgedByUserId] int NULL,
        [AcknowledgedByName] nvarchar(256) NULL,
        [Channel] int NULL,
        [CommunicatedTo] nvarchar(200) NULL,
        [Note] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_LabCriticalAlerts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LabCriticalAlerts_LaboratoryOrders_LaboratoryOrderId] FOREIGN KEY ([LaboratoryOrderId]) REFERENCES [LaboratoryOrders] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LabCriticalAlerts_LaboratoryResults_LaboratoryResultId] FOREIGN KEY ([LaboratoryResultId]) REFERENCES [LaboratoryResults] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LabCriticalAlerts_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LabCriticalAlerts_StaffMembers_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    CREATE INDEX [IX_LabCriticalAlerts_AcknowledgedAt_RaisedAt] ON [LabCriticalAlerts] ([AcknowledgedAt], [RaisedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    CREATE INDEX [IX_LabCriticalAlerts_DoctorId_AcknowledgedAt] ON [LabCriticalAlerts] ([DoctorId], [AcknowledgedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    CREATE INDEX [IX_LabCriticalAlerts_LaboratoryOrderId] ON [LabCriticalAlerts] ([LaboratoryOrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    CREATE INDEX [IX_LabCriticalAlerts_LaboratoryResultId] ON [LabCriticalAlerts] ([LaboratoryResultId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    CREATE INDEX [IX_LabCriticalAlerts_PatientId] ON [LabCriticalAlerts] ([PatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206110806_LabCriticalValues'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206110806_LabCriticalValues', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206115328_ClinicalFavoritesAndTemplates'
)
BEGIN
    CREATE TABLE [ClinicalFavorites] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [UserId] int NOT NULL,
        [Kind] int NOT NULL,
        [Code] nvarchar(10) NULL,
        [Label] nvarchar(300) NOT NULL,
        [ProductId] int NULL,
        [Dosage] nvarchar(100) NULL,
        [Frequency] nvarchar(100) NULL,
        [Duration] nvarchar(100) NULL,
        [Quantity] int NULL,
        [Instructions] nvarchar(500) NULL,
        [DisplayOrder] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_ClinicalFavorites] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206115328_ClinicalFavoritesAndTemplates'
)
BEGIN
    CREATE TABLE [ClinicalTemplates] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [OwnerUserId] int NULL,
        [DepartmentId] int NULL,
        [Name] nvarchar(200) NOT NULL,
        [ChiefComplaint] nvarchar(2000) NULL,
        [Notes] nvarchar(4000) NULL,
        [Diagnosis] nvarchar(2000) NULL,
        [DiagnosisCode] nvarchar(10) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_ClinicalTemplates] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206115328_ClinicalFavoritesAndTemplates'
)
BEGIN
    CREATE INDEX [IX_ClinicalFavorites_UserId_Kind] ON [ClinicalFavorites] ([UserId], [Kind]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206115328_ClinicalFavoritesAndTemplates'
)
BEGIN
    CREATE INDEX [IX_ClinicalTemplates_HospitalId_OwnerUserId] ON [ClinicalTemplates] ([HospitalId], [OwnerUserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206115328_ClinicalFavoritesAndTemplates'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206115328_ClinicalFavoritesAndTemplates', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206142916_NursingTasksAndHandover'
)
BEGIN
    CREATE TABLE [NursingHandovers] (
        [Id] int NOT NULL IDENTITY,
        [AdmissionId] int NOT NULL,
        [ShiftDate] date NOT NULL,
        [Shift] int NOT NULL,
        [Situation] nvarchar(2000) NOT NULL,
        [Background] nvarchar(4000) NULL,
        [Assessment] nvarchar(4000) NULL,
        [Recommendation] nvarchar(4000) NULL,
        [WrittenAt] datetime2 NOT NULL,
        [AuthorUserId] int NULL,
        [AuthorName] nvarchar(256) NULL,
        [AcknowledgedAt] datetime2 NULL,
        [AcknowledgedByUserId] int NULL,
        [AcknowledgedByName] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_NursingHandovers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NursingHandovers_Admissions_AdmissionId] FOREIGN KEY ([AdmissionId]) REFERENCES [Admissions] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206142916_NursingTasksAndHandover'
)
BEGIN
    CREATE TABLE [NursingTasks] (
        [Id] int NOT NULL IDENTITY,
        [AdmissionId] int NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Category] int NOT NULL,
        [DueAt] datetime2 NOT NULL,
        [RepeatEveryHours] int NULL,
        [Details] nvarchar(1000) NULL,
        [Status] int NOT NULL,
        [CompletedAt] datetime2 NULL,
        [CompletedByName] nvarchar(256) NULL,
        [CompletionNote] nvarchar(500) NULL,
        [CreatedByName] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_NursingTasks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NursingTasks_Admissions_AdmissionId] FOREIGN KEY ([AdmissionId]) REFERENCES [Admissions] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206142916_NursingTasksAndHandover'
)
BEGIN
    CREATE INDEX [IX_NursingHandovers_AdmissionId_ShiftDate_Shift] ON [NursingHandovers] ([AdmissionId], [ShiftDate], [Shift]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206142916_NursingTasksAndHandover'
)
BEGIN
    CREATE INDEX [IX_NursingTasks_AdmissionId_Status_DueAt] ON [NursingTasks] ([AdmissionId], [Status], [DueAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206142916_NursingTasksAndHandover'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206142916_NursingTasksAndHandover', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    ALTER TABLE [Invoices] ADD [DiscountAmount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [DiscountLimitFinancePercent] decimal(5,2) NOT NULL DEFAULT 25.0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [DiscountLimitStaffPercent] decimal(5,2) NOT NULL DEFAULT 10.0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE TABLE [DailyClosings] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [FacilityId] int NULL,
        [BusinessDate] date NOT NULL,
        [InvoicesCount] int NOT NULL,
        [InvoicedTotal] decimal(18,2) NOT NULL,
        [CollectedTotal] decimal(18,2) NOT NULL,
        [CashCollected] decimal(18,2) NOT NULL,
        [RefundsTotal] decimal(18,2) NOT NULL,
        [DiscountsTotal] decimal(18,2) NOT NULL,
        [CreditNotesTotal] decimal(18,2) NOT NULL,
        [ExpensesTotal] decimal(18,2) NOT NULL,
        [ExpensesPaidTotal] decimal(18,2) NOT NULL,
        [CashDifference] decimal(18,2) NOT NULL,
        [ClosedAt] datetime2 NOT NULL,
        [ClosedByUserId] int NULL,
        [ClosedByName] nvarchar(256) NULL,
        [Note] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_DailyClosings] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE TABLE [ExpenseCategories] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [Name] nvarchar(150) NOT NULL,
        [AccountCode] nvarchar(30) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_ExpenseCategories] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE TABLE [InvoiceDiscounts] (
        [Id] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [Kind] int NOT NULL,
        [Value] decimal(18,2) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Percent] decimal(9,2) NOT NULL,
        [Reason] nvarchar(500) NOT NULL,
        [Status] int NOT NULL,
        [RequestedAt] datetime2 NOT NULL,
        [RequestedByUserId] int NULL,
        [RequestedByName] nvarchar(256) NULL,
        [DecidedAt] datetime2 NULL,
        [DecidedByUserId] int NULL,
        [DecidedByName] nvarchar(256) NULL,
        [DecisionNote] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_InvoiceDiscounts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InvoiceDiscounts_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE TABLE [Expenses] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NULL,
        [FacilityId] int NULL,
        [CategoryId] int NOT NULL,
        [SupplierId] int NULL,
        [PayeeName] nvarchar(200) NULL,
        [ExpenseDate] datetime2 NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [DocumentNumber] nvarchar(100) NULL,
        [DueDate] datetime2 NULL,
        [PaidAt] datetime2 NULL,
        [PaymentMethod] nvarchar(50) NULL,
        [PaymentReference] nvarchar(100) NULL,
        [CashRegisterSessionId] int NULL,
        [RecordedByName] nvarchar(256) NULL,
        [Notes] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Expenses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Expenses_ExpenseCategories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [ExpenseCategories] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE INDEX [IX_DailyClosings_HospitalId_FacilityId_BusinessDate] ON [DailyClosings] ([HospitalId], [FacilityId], [BusinessDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE INDEX [IX_Expenses_CashRegisterSessionId] ON [Expenses] ([CashRegisterSessionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE INDEX [IX_Expenses_CategoryId] ON [Expenses] ([CategoryId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE INDEX [IX_Expenses_HospitalId_ExpenseDate] ON [Expenses] ([HospitalId], [ExpenseDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE INDEX [IX_InvoiceDiscounts_InvoiceId_Status] ON [InvoiceDiscounts] ([InvoiceId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    CREATE INDEX [IX_InvoiceDiscounts_Status] ON [InvoiceDiscounts] ([Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144136_FinanceDiscountsExpensesDailyClose'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206144136_FinanceDiscountsExpensesDailyClose', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    ALTER TABLE [Products] ADD [Barcode] nvarchar(64) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE TABLE [StockTransfers] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [Number] nvarchar(30) NOT NULL,
        [FromFacilityId] int NOT NULL,
        [ToFacilityId] int NOT NULL,
        [Status] int NOT NULL,
        [RequestedAt] datetime2 NOT NULL,
        [RequestedByName] nvarchar(256) NULL,
        [RequestNote] nvarchar(500) NULL,
        [ShippedAt] datetime2 NULL,
        [ShippedByName] nvarchar(256) NULL,
        [ReceivedAt] datetime2 NULL,
        [ReceivedByName] nvarchar(256) NULL,
        [ReceiveNote] nvarchar(500) NULL,
        [CancelledAt] datetime2 NULL,
        [CancelledByName] nvarchar(256) NULL,
        [CancelReason] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StockTransfers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE TABLE [StockWriteOffs] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [FacilityId] int NULL,
        [Number] nvarchar(30) NOT NULL,
        [Kind] int NOT NULL,
        [SupplierId] int NULL,
        [SupplierName] nvarchar(200) NULL,
        [SupplierReference] nvarchar(100) NULL,
        [Reason] nvarchar(500) NOT NULL,
        [PostedAt] datetime2 NOT NULL,
        [PostedByName] nvarchar(256) NULL,
        [TotalValue] decimal(18,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StockWriteOffs] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE TABLE [StockTransferLines] (
        [Id] int NOT NULL IDENTITY,
        [StockTransferId] int NOT NULL,
        [ProductId] int NOT NULL,
        [QuantityRequested] int NOT NULL,
        [QuantityShipped] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StockTransferLines] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StockTransferLines_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockTransferLines_StockTransfers_StockTransferId] FOREIGN KEY ([StockTransferId]) REFERENCES [StockTransfers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE TABLE [StockWriteOffLines] (
        [Id] int NOT NULL IDENTITY,
        [StockWriteOffId] int NOT NULL,
        [ProductId] int NOT NULL,
        [StockBatchId] int NOT NULL,
        [BatchNumber] nvarchar(100) NULL,
        [ExpiryDate] datetime2 NULL,
        [Quantity] int NOT NULL,
        [UnitCost] decimal(18,4) NOT NULL,
        [Value] decimal(18,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StockWriteOffLines] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StockWriteOffLines_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockWriteOffLines_StockWriteOffs_StockWriteOffId] FOREIGN KEY ([StockWriteOffId]) REFERENCES [StockWriteOffs] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE TABLE [StockTransferPicks] (
        [Id] int NOT NULL IDENTITY,
        [StockTransferLineId] int NOT NULL,
        [SourceBatchId] int NOT NULL,
        [DestinationBatchId] int NULL,
        [BatchNumber] nvarchar(100) NULL,
        [ExpiryDate] datetime2 NULL,
        [UnitCost] decimal(18,4) NULL,
        [Quantity] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StockTransferPicks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StockTransferPicks_StockTransferLines_StockTransferLineId] FOREIGN KEY ([StockTransferLineId]) REFERENCES [StockTransferLines] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Products_Barcode] ON [Products] ([Barcode]) WHERE [Barcode] IS NOT NULL AND [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE INDEX [IX_StockTransferLines_ProductId] ON [StockTransferLines] ([ProductId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE INDEX [IX_StockTransferLines_StockTransferId] ON [StockTransferLines] ([StockTransferId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE INDEX [IX_StockTransferPicks_StockTransferLineId] ON [StockTransferPicks] ([StockTransferLineId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE INDEX [IX_StockTransfers_HospitalId_Status] ON [StockTransfers] ([HospitalId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE INDEX [IX_StockWriteOffLines_ProductId] ON [StockWriteOffLines] ([ProductId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE INDEX [IX_StockWriteOffLines_StockWriteOffId] ON [StockWriteOffLines] ([StockWriteOffId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    CREATE INDEX [IX_StockWriteOffs_HospitalId_PostedAt] ON [StockWriteOffs] ([HospitalId], [PostedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206145823_PharmacyTransfersWriteOffsBarcode'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206145823_PharmacyTransfersWriteOffsBarcode', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151044_StaffRosterShiftsLeaves'
)
BEGIN
    CREATE TABLE [StaffLeaves] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [StaffMemberId] int NOT NULL,
        [Kind] int NOT NULL,
        [FromDate] date NOT NULL,
        [ToDate] date NOT NULL,
        [Status] int NOT NULL,
        [Reason] nvarchar(500) NULL,
        [RequestedAt] datetime2 NOT NULL,
        [RequestedByName] nvarchar(256) NULL,
        [DecidedAt] datetime2 NULL,
        [DecidedByName] nvarchar(256) NULL,
        [DecisionNote] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StaffLeaves] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffLeaves_StaffMembers_StaffMemberId] FOREIGN KEY ([StaffMemberId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151044_StaffRosterShiftsLeaves'
)
BEGIN
    CREATE TABLE [StaffShifts] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [StaffMemberId] int NOT NULL,
        [DepartmentId] int NULL,
        [Kind] int NOT NULL,
        [StartsAt] datetime2 NOT NULL,
        [EndsAt] datetime2 NOT NULL,
        [Note] nvarchar(300) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_StaffShifts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffShifts_StaffMembers_StaffMemberId] FOREIGN KEY ([StaffMemberId]) REFERENCES [StaffMembers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151044_StaffRosterShiftsLeaves'
)
BEGIN
    CREATE INDEX [IX_StaffLeaves_HospitalId_FromDate] ON [StaffLeaves] ([HospitalId], [FromDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151044_StaffRosterShiftsLeaves'
)
BEGIN
    CREATE INDEX [IX_StaffLeaves_StaffMemberId] ON [StaffLeaves] ([StaffMemberId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151044_StaffRosterShiftsLeaves'
)
BEGIN
    CREATE INDEX [IX_StaffShifts_HospitalId_StartsAt] ON [StaffShifts] ([HospitalId], [StartsAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151044_StaffRosterShiftsLeaves'
)
BEGIN
    CREATE INDEX [IX_StaffShifts_StaffMemberId_StartsAt] ON [StaffShifts] ([StaffMemberId], [StartsAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151044_StaffRosterShiftsLeaves'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206151044_StaffRosterShiftsLeaves', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    CREATE TABLE [Rooms] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [FacilityId] int NOT NULL,
        [DepartmentId] int NULL,
        [Name] nvarchar(150) NOT NULL,
        [Code] nvarchar(30) NULL,
        [Kind] int NOT NULL,
        [Floor] nvarchar(30) NULL,
        [Status] int NOT NULL,
        [StatusNote] nvarchar(300) NULL,
        [StatusChangedAt] datetime2 NULL,
        [Note] nvarchar(500) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Rooms] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    CREATE TABLE [Equipment] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [FacilityId] int NOT NULL,
        [RoomId] int NULL,
        [Name] nvarchar(200) NOT NULL,
        [InventoryNumber] nvarchar(50) NOT NULL,
        [Category] nvarchar(100) NULL,
        [Manufacturer] nvarchar(150) NULL,
        [Model] nvarchar(150) NULL,
        [SerialNumber] nvarchar(100) NULL,
        [PurchaseDate] date NULL,
        [WarrantyUntil] date NULL,
        [Status] int NOT NULL,
        [StatusNote] nvarchar(300) NULL,
        [MaintenanceIntervalDays] int NULL,
        [LastMaintenanceOn] date NULL,
        [NextMaintenanceDue] date NULL,
        [Note] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_Equipment] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Equipment_Rooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [Rooms] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    CREATE TABLE [MaintenanceRecords] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [EquipmentId] int NOT NULL,
        [Kind] int NOT NULL,
        [PerformedOn] date NOT NULL,
        [PerformedBy] nvarchar(200) NULL,
        [Cost] decimal(18,2) NULL,
        [Description] nvarchar(2000) NOT NULL,
        [StatusAfter] int NOT NULL,
        [NextDueOn] date NULL,
        [RecordedByName] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_MaintenanceRecords] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MaintenanceRecords_Equipment_EquipmentId] FOREIGN KEY ([EquipmentId]) REFERENCES [Equipment] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Equipment_HospitalId_InventoryNumber] ON [Equipment] ([HospitalId], [InventoryNumber]) WHERE [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    CREATE INDEX [IX_Equipment_HospitalId_NextMaintenanceDue] ON [Equipment] ([HospitalId], [NextMaintenanceDue]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    CREATE INDEX [IX_Equipment_RoomId] ON [Equipment] ([RoomId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    CREATE INDEX [IX_MaintenanceRecords_EquipmentId_PerformedOn] ON [MaintenanceRecords] ([EquipmentId], [PerformedOn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    CREATE INDEX [IX_Rooms_HospitalId_FacilityId] ON [Rooms] ([HospitalId], [FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206151851_RoomsEquipmentMaintenance'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206151851_RoomsEquipmentMaintenance', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206152819_NotificationTemplates'
)
BEGIN
    CREATE TABLE [NotificationTemplates] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [Kind] int NOT NULL,
        [Channel] int NOT NULL,
        [Subject] nvarchar(200) NULL,
        [Body] nvarchar(4000) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_NotificationTemplates] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206152819_NotificationTemplates'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_NotificationTemplates_HospitalId_Kind_Channel] ON [NotificationTemplates] ([HospitalId], [Kind], [Channel]) WHERE [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206152819_NotificationTemplates'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206152819_NotificationTemplates', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206153558_AccountSecuritySessions'
)
BEGIN
    CREATE TABLE [LoginAttempts] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NULL,
        [HospitalId] int NULL,
        [Email] nvarchar(256) NOT NULL,
        [Succeeded] bit NOT NULL,
        [Failure] int NULL,
        [IpAddress] nvarchar(64) NULL,
        [UserAgent] nvarchar(300) NULL,
        [At] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_LoginAttempts] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206153558_AccountSecuritySessions'
)
BEGIN
    CREATE TABLE [UserSessions] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [HospitalId] int NULL,
        [SessionKey] nvarchar(64) NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [LastSeenAt] datetime2 NOT NULL,
        [IpAddress] nvarchar(64) NULL,
        [UserAgent] nvarchar(300) NULL,
        [RevokedAt] datetime2 NULL,
        [RevokedBy] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_UserSessions] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206153558_AccountSecuritySessions'
)
BEGIN
    CREATE INDEX [IX_LoginAttempts_HospitalId_At] ON [LoginAttempts] ([HospitalId], [At]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206153558_AccountSecuritySessions'
)
BEGIN
    CREATE INDEX [IX_LoginAttempts_UserId_At] ON [LoginAttempts] ([UserId], [At]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206153558_AccountSecuritySessions'
)
BEGIN
    CREATE UNIQUE INDEX [IX_UserSessions_SessionKey] ON [UserSessions] ([SessionKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206153558_AccountSecuritySessions'
)
BEGIN
    CREATE INDEX [IX_UserSessions_UserId_ExpiresAt] ON [UserSessions] ([UserId], [ExpiresAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206153558_AccountSecuritySessions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206153558_AccountSecuritySessions', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206154418_PatientPhotos'
)
BEGIN
    CREATE TABLE [PatientPhotos] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [Content] varbinary(max) NOT NULL,
        [ContentType] nvarchar(50) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PatientPhotos] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PatientPhotos_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206154418_PatientPhotos'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PatientPhotos_PatientId] ON [PatientPhotos] ([PatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206154418_PatientPhotos'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206154418_PatientPhotos', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE TABLE [PortalFamilyLinks] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [GuardianPatientId] int NOT NULL,
        [DependentPatientId] int NOT NULL,
        [Relationship] nvarchar(50) NOT NULL,
        [RevokedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PortalFamilyLinks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PortalFamilyLinks_Patients_DependentPatientId] FOREIGN KEY ([DependentPatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PortalFamilyLinks_Patients_GuardianPatientId] FOREIGN KEY ([GuardianPatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE TABLE [PortalThreads] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [PatientId] int NOT NULL,
        [DoctorId] int NULL,
        [Category] int NOT NULL,
        [Subject] nvarchar(200) NOT NULL,
        [Status] int NOT NULL,
        [LastMessageAt] datetime2 NOT NULL,
        [UnreadByPatient] bit NOT NULL,
        [UnreadByStaff] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PortalThreads] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PortalThreads_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE TABLE [PortalMessages] (
        [Id] int NOT NULL IDENTITY,
        [ThreadId] int NOT NULL,
        [FromPatient] bit NOT NULL,
        [AuthorUserId] int NULL,
        [AuthorName] nvarchar(256) NOT NULL,
        [Body] nvarchar(4000) NOT NULL,
        [SentAt] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_PortalMessages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PortalMessages_PortalThreads_ThreadId] FOREIGN KEY ([ThreadId]) REFERENCES [PortalThreads] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE INDEX [IX_PortalFamilyLinks_DependentPatientId] ON [PortalFamilyLinks] ([DependentPatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE INDEX [IX_PortalFamilyLinks_GuardianPatientId_DependentPatientId] ON [PortalFamilyLinks] ([GuardianPatientId], [DependentPatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE INDEX [IX_PortalMessages_ThreadId_SentAt] ON [PortalMessages] ([ThreadId], [SentAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE INDEX [IX_PortalThreads_HospitalId_Status_LastMessageAt] ON [PortalThreads] ([HospitalId], [Status], [LastMessageAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    CREATE INDEX [IX_PortalThreads_PatientId_LastMessageAt] ON [PortalThreads] ([PatientId], [LastMessageAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206155533_PortalMessagesFamily'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206155533_PortalMessagesFamily', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206194842_HospitalDisabledModules'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [DisabledModules] nvarchar(200) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206194842_HospitalDisabledModules'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206194842_HospitalDisabledModules', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206195415_FiscalReceipts'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [FiscalMode] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206195415_FiscalReceipts'
)
BEGIN
    ALTER TABLE [Hospitals] ADD [FiscalSince] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206195415_FiscalReceipts'
)
BEGIN
    CREATE TABLE [FiscalReceipts] (
        [Id] int NOT NULL IDENTITY,
        [HospitalId] int NOT NULL,
        [PaymentId] int NOT NULL,
        [Mode] int NOT NULL,
        [FiscalNumber] nvarchar(50) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [CorrectsNumber] nvarchar(50) NULL,
        [IssuedAt] datetime2 NOT NULL,
        [IssuedByName] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_FiscalReceipts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_FiscalReceipts_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [Payments] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206195415_FiscalReceipts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_FiscalReceipts_HospitalId_FiscalNumber] ON [FiscalReceipts] ([HospitalId], [FiscalNumber]) WHERE [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206195415_FiscalReceipts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_FiscalReceipts_PaymentId] ON [FiscalReceipts] ([PaymentId]) WHERE [IsDeleted] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206195415_FiscalReceipts'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206195415_FiscalReceipts', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    ALTER TABLE [Visits] ADD [AppointmentId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    ALTER TABLE [Visits] ADD [CompletedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    ALTER TABLE [Visits] ADD [QueueTicketId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    ALTER TABLE [Visits] ADD [Status] int NOT NULL DEFAULT 1;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    ALTER TABLE [ServiceItems] ADD [DurationMinutes] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    ALTER TABLE [Appointments] ADD [ServiceItemId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    ALTER TABLE [Appointments] ADD [StatusReason] nvarchar(300) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    CREATE TABLE [AppointmentWaitlist] (
        [Id] int NOT NULL IDENTITY,
        [PatientId] int NOT NULL,
        [DoctorId] int NULL,
        [PreferredFrom] date NULL,
        [PreferredTo] date NULL,
        [Notes] nvarchar(500) NULL,
        [IsUrgent] bit NOT NULL,
        [Status] int NOT NULL,
        [AppointmentId] int NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2 NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_AppointmentWaitlist] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AppointmentWaitlist_Patients_PatientId] FOREIGN KEY ([PatientId]) REFERENCES [Patients] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    CREATE INDEX [IX_Visits_AppointmentId] ON [Visits] ([AppointmentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    CREATE INDEX [IX_AppointmentWaitlist_PatientId] ON [AppointmentWaitlist] ([PatientId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    CREATE INDEX [IX_AppointmentWaitlist_Status_DoctorId] ON [AppointmentWaitlist] ([Status], [DoctorId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206210102_VisitFlowAndWaitlist'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206210102_VisitFlowAndWaitlist', N'8.0.11');
END;
GO

COMMIT;
GO

