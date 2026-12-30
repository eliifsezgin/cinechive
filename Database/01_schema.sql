/* =====================================================================
   Cinechive - 01_schema.sql
   Veri tabanını (yoksa) oluşturur, tabloları silip yeniden kurar.
   Tekrar tekrar çalıştırılabilir. DİKKAT: mevcut veriler silinir.
   ===================================================================== */
IF DB_ID(N'Cinechive') IS NULL
    CREATE DATABASE Cinechive;
GO

USE Cinechive;
GO

/* Koruma: içinde kullanıcı olan bir veri tabanında bu dosya HİÇBİR ŞEY yapmaz (mevcut veriler silinmesin).
   Baştan kurmak için önce Cinechive veri tabanını kendiniz silin. */
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = OBJECT_ID(N'dbo.Users', N'U') AND index_id IN (0, 1) AND rows > 0)
BEGIN
    RAISERROR(N'Veri tabanı dolu. Mevcut veriler korunsun diye kurulum durduruldu.', 16, 1);
    SET NOEXEC ON;
END
GO

/* ---------- Önce tablolar bağımlılık sırasının tersine göre silinir ---------- */
IF OBJECT_ID(N'dbo.ListItems',  N'U') IS NOT NULL DROP TABLE dbo.ListItems;
IF OBJECT_ID(N'dbo.UserLists',  N'U') IS NOT NULL DROP TABLE dbo.UserLists;
IF OBJECT_ID(N'dbo.FilmLikes',  N'U') IS NOT NULL DROP TABLE dbo.FilmLikes;
IF OBJECT_ID(N'dbo.Watchlist',  N'U') IS NOT NULL DROP TABLE dbo.Watchlist;
IF OBJECT_ID(N'dbo.DiaryLogs',  N'U') IS NOT NULL DROP TABLE dbo.DiaryLogs;
IF OBJECT_ID(N'dbo.FilmGenres', N'U') IS NOT NULL DROP TABLE dbo.FilmGenres;
IF OBJECT_ID(N'dbo.Films',      N'U') IS NOT NULL DROP TABLE dbo.Films;
IF OBJECT_ID(N'dbo.Genres',     N'U') IS NOT NULL DROP TABLE dbo.Genres;
IF OBJECT_ID(N'dbo.Directors',  N'U') IS NOT NULL DROP TABLE dbo.Directors;
IF OBJECT_ID(N'dbo.Users',      N'U') IS NOT NULL DROP TABLE dbo.Users;
IF OBJECT_ID(N'dbo.Roles',      N'U') IS NOT NULL DROP TABLE dbo.Roles;
GO

/* 1. Roles: sistem rolleri (Admin, User) */
CREATE TABLE dbo.Roles
(
    RoleId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
    RoleName NVARCHAR(20)      NOT NULL CONSTRAINT UQ_Roles_RoleName UNIQUE
);
GO

/* 2. Users: üyeler. Şifre açık metin DEĞİL; PBKDF2 hash + kullanıcıya özel salt saklanır. */
CREATE TABLE dbo.Users
(
    UserId       INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
    Username     NVARCHAR(30)      NOT NULL CONSTRAINT UQ_Users_Username UNIQUE,
    Email        NVARCHAR(100)     NOT NULL CONSTRAINT UQ_Users_Email UNIQUE,
    PasswordHash VARBINARY(32)     NOT NULL,
    PasswordSalt VARBINARY(16)     NOT NULL,
    FullName     NVARCHAR(100)     NOT NULL,
    Bio          NVARCHAR(500)     NULL,
    AvatarUrl    NVARCHAR(300)     NULL,
    RoleId       INT               NOT NULL,
    IsActive     BIT               NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
    CreatedAt    DATETIME2(0)      NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (SYSDATETIME()),
    LastLoginAt  DATETIME2(0)      NULL,
    CONSTRAINT FK_Users_Roles FOREIGN KEY (RoleId) REFERENCES dbo.Roles(RoleId), -- ON DELETE NO ACTION: kullanıcısı olan rol silinemez
    CONSTRAINT CK_Users_Username CHECK (LEN(Username) >= 3),
    CONSTRAINT CK_Users_Email CHECK (Email LIKE N'%_@_%._%')
);
GO

/* 3. Directors: yönetmenler */
CREATE TABLE dbo.Directors
(
    DirectorId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Directors PRIMARY KEY,
    FullName   NVARCHAR(100)     NOT NULL CONSTRAINT UQ_Directors_FullName UNIQUE,
    BirthYear  SMALLINT          NULL,
    Country    NVARCHAR(60)      NULL,
    CONSTRAINT CK_Directors_BirthYear CHECK (BirthYear IS NULL OR BirthYear BETWEEN 1850 AND 2025)
);
GO

/* 4. Genres: film türleri */
CREATE TABLE dbo.Genres
(
    GenreId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Genres PRIMARY KEY,
    GenreName NVARCHAR(50)      NOT NULL CONSTRAINT UQ_Genres_GenreName UNIQUE
);
GO

/* 5. Films: filmler. Aynı başlık + aynı yıl ikinci kez eklenemez. */
CREATE TABLE dbo.Films
(
    FilmId          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Films PRIMARY KEY,
    Title           NVARCHAR(200)     NOT NULL,
    OriginalTitle   NVARCHAR(200)     NULL,
    ReleaseYear     SMALLINT          NOT NULL,
    DurationMinutes SMALLINT          NOT NULL,
    Synopsis        NVARCHAR(1000)    NULL,
    PosterUrl       NVARCHAR(500)     NULL,
    DirectorId      INT               NOT NULL,
    CreatedAt       DATETIME2(0)      NOT NULL CONSTRAINT DF_Films_CreatedAt DEFAULT (SYSDATETIME()),
    -- ON DELETE NO ACTION: filmi olan yönetmen silinemez (uygulama anlamlı mesaj gösterir)
    CONSTRAINT FK_Films_Directors FOREIGN KEY (DirectorId) REFERENCES dbo.Directors(DirectorId),
    CONSTRAINT UQ_Films_Title_Year UNIQUE (Title, ReleaseYear),
    CONSTRAINT CK_Films_ReleaseYear CHECK (ReleaseYear BETWEEN 1888 AND 2100),
    CONSTRAINT CK_Films_Duration CHECK (DurationMinutes BETWEEN 1 AND 600)
);
GO

/* 6. FilmGenres: film <-> tür çoka-çok ilişki tablosu */
CREATE TABLE dbo.FilmGenres
(
    FilmId  INT NOT NULL,
    GenreId INT NOT NULL,
    CONSTRAINT PK_FilmGenres PRIMARY KEY (FilmId, GenreId),
    CONSTRAINT FK_FilmGenres_Films  FOREIGN KEY (FilmId)  REFERENCES dbo.Films(FilmId)   ON DELETE CASCADE,
    -- ON DELETE NO ACTION: bir filmde kullanılan tür silinemez
    CONSTRAINT FK_FilmGenres_Genres FOREIGN KEY (GenreId) REFERENCES dbo.Genres(GenreId)
);
GO

/* 7. DiaryLogs: izleme günlüğü (log). Aynı kullanıcı + film + tarih tekrar edemez. */
CREATE TABLE dbo.DiaryLogs
(
    LogId           INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DiaryLogs PRIMARY KEY,
    UserId          INT               NOT NULL,
    FilmId          INT               NOT NULL,
    WatchedDate     DATE              NOT NULL,
    Rating          DECIMAL(2,1)      NOT NULL,
    ReviewText      NVARCHAR(2000)    NULL,
    IsRewatch       BIT               NOT NULL CONSTRAINT DF_DiaryLogs_IsRewatch DEFAULT (0),
    ContainsSpoiler BIT               NOT NULL CONSTRAINT DF_DiaryLogs_ContainsSpoiler DEFAULT (0),
    CreatedAt       DATETIME2(0)      NOT NULL CONSTRAINT DF_DiaryLogs_CreatedAt DEFAULT (SYSDATETIME()),
    UpdatedAt       DATETIME2(0)      NULL,
    CONSTRAINT FK_DiaryLogs_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
    CONSTRAINT FK_DiaryLogs_Films FOREIGN KEY (FilmId) REFERENCES dbo.Films(FilmId) ON DELETE CASCADE,
    CONSTRAINT UQ_DiaryLogs_User_Film_Date UNIQUE (UserId, FilmId, WatchedDate),
    -- 0.5 ile 5.0 arası ve yalnızca yarım adımlar (0.5, 1.0, 1.5 ...)
    CONSTRAINT CK_DiaryLogs_Rating CHECK (Rating BETWEEN 0.5 AND 5.0 AND (Rating * 2) = FLOOR(Rating * 2))
);
GO

/* 8. Watchlist: izlenecekler listesi */
CREATE TABLE dbo.Watchlist
(
    UserId  INT          NOT NULL,
    FilmId  INT          NOT NULL,
    AddedAt DATETIME2(0) NOT NULL CONSTRAINT DF_Watchlist_AddedAt DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_Watchlist PRIMARY KEY (UserId, FilmId),
    CONSTRAINT FK_Watchlist_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
    CONSTRAINT FK_Watchlist_Films FOREIGN KEY (FilmId) REFERENCES dbo.Films(FilmId) ON DELETE CASCADE
);
GO

/* 9. FilmLikes: beğeniler */
CREATE TABLE dbo.FilmLikes
(
    UserId  INT          NOT NULL,
    FilmId  INT          NOT NULL,
    LikedAt DATETIME2(0) NOT NULL CONSTRAINT DF_FilmLikes_LikedAt DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_FilmLikes PRIMARY KEY (UserId, FilmId),
    CONSTRAINT FK_FilmLikes_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
    CONSTRAINT FK_FilmLikes_Films FOREIGN KEY (FilmId) REFERENCES dbo.Films(FilmId) ON DELETE CASCADE
);
GO

/* 10a. UserLists: kullanıcıların özel listeleri (Öncelik 2) */
CREATE TABLE dbo.UserLists
(
    ListId      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserLists PRIMARY KEY,
    UserId      INT               NOT NULL,
    ListName    NVARCHAR(100)     NOT NULL,
    Description NVARCHAR(500)     NULL,
    IsPublic    BIT               NOT NULL CONSTRAINT DF_UserLists_IsPublic DEFAULT (1),
    CreatedAt   DATETIME2(0)      NOT NULL CONSTRAINT DF_UserLists_CreatedAt DEFAULT (SYSDATETIME()),
    CONSTRAINT FK_UserLists_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
    CONSTRAINT UQ_UserLists_User_Name UNIQUE (UserId, ListName)
);
GO

/* 10b. ListItems: liste içindeki filmler (Öncelik 2) */
CREATE TABLE dbo.ListItems
(
    ListId   INT          NOT NULL,
    FilmId   INT          NOT NULL,
    Position INT          NOT NULL,
    AddedAt  DATETIME2(0) NOT NULL CONSTRAINT DF_ListItems_AddedAt DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_ListItems PRIMARY KEY (ListId, FilmId),
    CONSTRAINT FK_ListItems_UserLists FOREIGN KEY (ListId) REFERENCES dbo.UserLists(ListId) ON DELETE CASCADE,
    CONSTRAINT FK_ListItems_Films     FOREIGN KEY (FilmId) REFERENCES dbo.Films(FilmId)     ON DELETE CASCADE,
    CONSTRAINT CK_ListItems_Position CHECK (Position >= 1)
);
GO

/* Sık kullanılan sorgular için indeksler */
CREATE INDEX IX_Films_DirectorId   ON dbo.Films(DirectorId);
CREATE INDEX IX_FilmGenres_GenreId ON dbo.FilmGenres(GenreId);
CREATE INDEX IX_DiaryLogs_FilmId   ON dbo.DiaryLogs(FilmId);
CREATE INDEX IX_DiaryLogs_UserId_WatchedDate ON dbo.DiaryLogs(UserId, WatchedDate DESC);
GO

PRINT N'Cinechive şeması oluşturuldu.';
GO

SET NOEXEC OFF;
GO
