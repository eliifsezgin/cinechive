/* =====================================================================
   Cinechive - 07_parties.sql
   Birlikte izleme gecesi: davet, film önerme, oylama, kazananı duyurma.
     WatchParties.Status : 0 = oylama açık, 1 = film belli oldu, 2 = iptal
     PartyMembers.Status : 0 = davetli, 1 = katılıyor, 2 = katılmıyor
     Notifications.Type  : 4 = davet, 5 = kazanan film, 6 = iptal, 7 = davetli katıldı
   Gece silinince üyeler, öneriler, oylar ve bildirimler CASCADE ile silinir.
   Kullanıcı silinirken ilgili satırları uygulama (UserRepository) temizler.
   Mevcut verilere dokunmaz; tekrar çalıştırılabilir.
   ===================================================================== */
USE Cinechive;
GO

IF OBJECT_ID('dbo.WatchParties', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WatchParties
    (
        PartyId      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_WatchParties PRIMARY KEY,
        HostId       INT           NOT NULL,
        Title        NVARCHAR(100) NOT NULL,
        Note         NVARCHAR(300) NULL,
        EventDate    DATETIME2(0)  NOT NULL,
        Status       TINYINT       NOT NULL CONSTRAINT DF_WatchParties_Status DEFAULT (0),
        WinnerFilmId INT           NULL,
        WasTie       BIT           NOT NULL CONSTRAINT DF_WatchParties_WasTie DEFAULT (0),
        CreatedAt    DATETIME2(0)  NOT NULL CONSTRAINT DF_WatchParties_CreatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT FK_WatchParties_Host   FOREIGN KEY (HostId)       REFERENCES dbo.Users(UserId),
        CONSTRAINT FK_WatchParties_Winner FOREIGN KEY (WinnerFilmId) REFERENCES dbo.Films(FilmId),
        CONSTRAINT CK_WatchParties_Status CHECK (Status IN (0, 1, 2)),
        CONSTRAINT CK_WatchParties_Winner CHECK (Status <> 1 OR WinnerFilmId IS NOT NULL)
    );
END
GO

IF OBJECT_ID('dbo.PartyMembers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PartyMembers
    (
        PartyId INT     NOT NULL,
        UserId  INT     NOT NULL,
        Status  TINYINT NOT NULL CONSTRAINT DF_PartyMembers_Status DEFAULT (0),
        CONSTRAINT PK_PartyMembers PRIMARY KEY (PartyId, UserId),
        CONSTRAINT FK_PartyMembers_Party FOREIGN KEY (PartyId) REFERENCES dbo.WatchParties(PartyId) ON DELETE CASCADE,
        CONSTRAINT FK_PartyMembers_User  FOREIGN KEY (UserId)  REFERENCES dbo.Users(UserId),
        CONSTRAINT CK_PartyMembers_Status CHECK (Status IN (0, 1, 2))
    );
    CREATE INDEX IX_PartyMembers_User ON dbo.PartyMembers (UserId, PartyId);
END
GO

IF OBJECT_ID('dbo.PartyFilms', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PartyFilms
    (
        PartyId INT          NOT NULL,
        FilmId  INT          NOT NULL,
        AddedBy INT          NULL,      -- öneren hesabını silerse NULL olur, öneri kalır
        AddedAt DATETIME2(0) NOT NULL CONSTRAINT DF_PartyFilms_AddedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_PartyFilms PRIMARY KEY (PartyId, FilmId),
        CONSTRAINT FK_PartyFilms_Party FOREIGN KEY (PartyId) REFERENCES dbo.WatchParties(PartyId) ON DELETE CASCADE,
        CONSTRAINT FK_PartyFilms_Film  FOREIGN KEY (FilmId)  REFERENCES dbo.Films(FilmId) ON DELETE CASCADE,
        CONSTRAINT FK_PartyFilms_User  FOREIGN KEY (AddedBy) REFERENCES dbo.Users(UserId)
    );
END
GO

IF OBJECT_ID('dbo.PartyVotes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PartyVotes
    (
        PartyId INT NOT NULL,
        FilmId  INT NOT NULL,
        UserId  INT NOT NULL,
        CONSTRAINT PK_PartyVotes PRIMARY KEY (PartyId, FilmId, UserId),
        CONSTRAINT FK_PartyVotes_Film FOREIGN KEY (PartyId, FilmId) REFERENCES dbo.PartyFilms(PartyId, FilmId) ON DELETE CASCADE,
        CONSTRAINT FK_PartyVotes_User FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId)
    );
END
GO

IF COL_LENGTH('dbo.Notifications', 'PartyId') IS NULL
BEGIN
    ALTER TABLE dbo.Notifications ADD PartyId INT NULL
        CONSTRAINT FK_Notifications_Party FOREIGN KEY REFERENCES dbo.WatchParties(PartyId) ON DELETE CASCADE;
    ALTER TABLE dbo.Notifications DROP CONSTRAINT CK_Notifications_Type;
    ALTER TABLE dbo.Notifications ADD CONSTRAINT CK_Notifications_Type CHECK (Type BETWEEN 1 AND 7);
END
GO
