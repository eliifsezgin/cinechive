/* =====================================================================
   Cinechive - 06_notifications.sql
   Bildirimler: biri seni takip ettiğinde, logunu beğendiğinde veya
   loguna yorum yaptığında alıcıya bir satır eklenir.
     Type: 1 = takip, 2 = log beğenisi, 3 = yorum
   Kullanıcı silinirken bildirimleri uygulama (UserRepository) siler;
   log silinince ilgili bildirimler CASCADE ile silinir.
   CommentId için FK yoktur (SQL Server birden fazla cascade yoluna izin vermez);
   yorum silinirken bildirimi uygulama aynı komutta siler.
   Mevcut verilere dokunmaz; tekrar çalıştırılabilir.
   ===================================================================== */
USE Cinechive;
GO

IF OBJECT_ID('dbo.Notifications', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Notifications
    (
        NotificationId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Notifications PRIMARY KEY,
        UserId         INT          NOT NULL,   -- bildirimi alan
        ActorId        INT          NOT NULL,   -- işlemi yapan
        Type           TINYINT      NOT NULL,
        LogId          INT          NULL,
        CommentId      INT          NULL,
        IsRead         BIT          NOT NULL CONSTRAINT DF_Notifications_IsRead DEFAULT (0),
        CreatedAt      DATETIME2(0) NOT NULL CONSTRAINT DF_Notifications_CreatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT FK_Notifications_User  FOREIGN KEY (UserId)  REFERENCES dbo.Users(UserId),
        CONSTRAINT FK_Notifications_Actor FOREIGN KEY (ActorId) REFERENCES dbo.Users(UserId),
        CONSTRAINT FK_Notifications_Log   FOREIGN KEY (LogId)   REFERENCES dbo.DiaryLogs(LogId) ON DELETE CASCADE,
        CONSTRAINT CK_Notifications_Type  CHECK (Type IN (1, 2, 3)),
        CONSTRAINT CK_Notifications_Self  CHECK (UserId <> ActorId)
    );
    -- Zil sayacı ve liste: alıcıya göre, yeniden eskiye
    CREATE INDEX IX_Notifications_User ON dbo.Notifications (UserId, IsRead, CreatedAt DESC);
END
GO
