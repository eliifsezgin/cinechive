/* =====================================================================
   Cinechive - 03_social.sql
   Sosyal özellikler: kullanıcı takibi, log beğenileri, log yorumları.
   Mevcut tablolara ve örnek verilere dokunmaz; tekrar çalıştırılabilir
   (tablo zaten varsa atlanır).

   Not: Users tablosuna bağlanan yabancı anahtarlarda ON DELETE CASCADE
   KULLANILMADI. DiaryLogs zaten Users'tan CASCADE ile silindiği için
   ikinci bir CASCADE yolu SQL Server'da "multiple cascade paths" hatası
   verir. Kullanıcı silinirken bu satırlar UserRepository.DeleteAsync
   içinde, tek transaction'da önce elle silinir.
   ===================================================================== */
USE Cinechive;
GO

/* ---------- UserFollows: kim kimi takip ediyor ---------- */
IF OBJECT_ID('dbo.UserFollows', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserFollows
    (
        FollowerId  INT       NOT NULL,   -- takip eden
        FolloweeId  INT       NOT NULL,   -- takip edilen
        FollowedAt  DATETIME2 NOT NULL CONSTRAINT DF_UserFollows_FollowedAt DEFAULT SYSDATETIME(),
        CONSTRAINT PK_UserFollows PRIMARY KEY (FollowerId, FolloweeId),   -- aynı kişiyi iki kez takip edemez
        CONSTRAINT FK_UserFollows_Follower FOREIGN KEY (FollowerId) REFERENCES dbo.Users(UserId),
        CONSTRAINT FK_UserFollows_Followee FOREIGN KEY (FolloweeId) REFERENCES dbo.Users(UserId),
        CONSTRAINT CK_UserFollows_NotSelf CHECK (FollowerId <> FolloweeId) -- kendini takip edemez
    );
    CREATE INDEX IX_UserFollows_Followee ON dbo.UserFollows (FolloweeId);
END
GO

/* ---------- LogLikes: bir günlük kaydının (incelemenin) beğenilmesi ---------- */
IF OBJECT_ID('dbo.LogLikes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.LogLikes
    (
        UserId   INT       NOT NULL,
        LogId    INT       NOT NULL,
        LikedAt  DATETIME2 NOT NULL CONSTRAINT DF_LogLikes_LikedAt DEFAULT SYSDATETIME(),
        CONSTRAINT PK_LogLikes PRIMARY KEY (UserId, LogId),              -- aynı log iki kez beğenilemez
        CONSTRAINT FK_LogLikes_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId),
        CONSTRAINT FK_LogLikes_DiaryLogs FOREIGN KEY (LogId) REFERENCES dbo.DiaryLogs(LogId) ON DELETE CASCADE
    );
    CREATE INDEX IX_LogLikes_Log ON dbo.LogLikes (LogId);
END
GO

/* ---------- LogComments: bir günlük kaydına yazılan yorumlar ---------- */
IF OBJECT_ID('dbo.LogComments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.LogComments
    (
        CommentId    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LogComments PRIMARY KEY,
        LogId        INT            NOT NULL,
        UserId       INT            NOT NULL,
        CommentText  NVARCHAR(500)  NOT NULL,
        CreatedAt    DATETIME2      NOT NULL CONSTRAINT DF_LogComments_CreatedAt DEFAULT SYSDATETIME(),
        CONSTRAINT FK_LogComments_DiaryLogs FOREIGN KEY (LogId) REFERENCES dbo.DiaryLogs(LogId) ON DELETE CASCADE,
        CONSTRAINT FK_LogComments_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId),
        CONSTRAINT CK_LogComments_Text CHECK (LEN(LTRIM(RTRIM(CommentText))) > 0)
    );
    CREATE INDEX IX_LogComments_Log ON dbo.LogComments (LogId, CreatedAt);
END
GO

/* ---------- Örnek sosyal veriler (yalnızca tablolar boşsa) ----------
   Kullanıcılar kullanıcı adıyla bulunur; seed'de yoksa satır eklenmez. */
IF NOT EXISTS (SELECT 1 FROM dbo.UserFollows)
BEGIN
    INSERT INTO dbo.UserFollows (FollowerId, FolloweeId)
    SELECT a.UserId, b.UserId
    FROM (VALUES ('sng','rcengel'), ('sng','mcetin'), ('rcengel','sng'), ('mcetin','sng'), ('mcetin','rcengel')) v(f, t)
    INNER JOIN dbo.Users a ON a.Username = v.f
    INNER JOIN dbo.Users b ON b.Username = v.t;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.LogLikes)
BEGIN
    -- Her kullanıcının takip ettiği kişinin incelemeli en yeni iki logunu beğenmesi
    INSERT INTO dbo.LogLikes (UserId, LogId)
    SELECT uf.FollowerId, x.LogId
    FROM dbo.UserFollows uf
    CROSS APPLY (SELECT TOP (2) l.LogId FROM dbo.DiaryLogs l
                 WHERE l.UserId = uf.FolloweeId AND l.ReviewText IS NOT NULL
                 ORDER BY l.WatchedDate DESC, l.LogId DESC) x;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.LogComments)
BEGIN
    INSERT INTO dbo.LogComments (LogId, UserId, CommentText)
    SELECT x.LogId, a.UserId, v.txt
    FROM (VALUES ('rcengel','sng',N'Kesinlikle katılıyorum, finali hâlâ aklımda.'),
                 ('sng','mcetin',N'Bunu ben de izlemeliyim, listeme ekledim.'),
                 ('mcetin','rcengel',N'Puanı biraz düşük bulmadın mı?')) v(yazan, sahip, txt)
    INNER JOIN dbo.Users a ON a.Username = v.yazan
    INNER JOIN dbo.Users b ON b.Username = v.sahip
    CROSS APPLY (SELECT TOP (1) l.LogId FROM dbo.DiaryLogs l
                 WHERE l.UserId = b.UserId AND l.ReviewText IS NOT NULL
                 ORDER BY l.WatchedDate DESC, l.LogId DESC) x;
END
GO
