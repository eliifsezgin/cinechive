/* =====================================================================
   Cinechive - 08_filmchat.sql
   Spoiler korumalı film sohbeti: yalnızca filmi loglayanlar okuyup yazabilir.
     FilmMessages.ReplyToId : yanıtlanan mesaj (FK yok; o mesaj silinirse yanıt kalır)
     Notifications.Type 8   : sohbette mesajına yanıt geldi (MessageId)
   Notifications.MessageId için FK yoktur (SQL Server çoklu cascade yoluna izin vermez);
   mesaj veya film silinirken ilgili bildirimleri uygulama temizler.
   Mevcut verilere dokunmaz; tekrar çalıştırılabilir.
   ===================================================================== */
USE Cinechive;
GO

IF OBJECT_ID('dbo.FilmMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.FilmMessages
    (
        MessageId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FilmMessages PRIMARY KEY,
        FilmId      INT            NOT NULL,
        UserId      INT            NOT NULL,
        ReplyToId   INT            NULL,
        MessageText NVARCHAR(1000) NOT NULL,
        CreatedAt   DATETIME2(0)   NOT NULL CONSTRAINT DF_FilmMessages_CreatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT FK_FilmMessages_Films FOREIGN KEY (FilmId) REFERENCES dbo.Films(FilmId) ON DELETE CASCADE,
        CONSTRAINT FK_FilmMessages_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        CONSTRAINT CK_FilmMessages_Text CHECK (LEN(MessageText) > 0)
    );
    CREATE INDEX IX_FilmMessages_Film ON dbo.FilmMessages (FilmId, MessageId);
    CREATE INDEX IX_FilmMessages_User ON dbo.FilmMessages (UserId, CreatedAt);
END
GO

IF COL_LENGTH('dbo.Notifications', 'MessageId') IS NULL
BEGIN
    ALTER TABLE dbo.Notifications ADD MessageId INT NULL;
    ALTER TABLE dbo.Notifications DROP CONSTRAINT CK_Notifications_Type;
    ALTER TABLE dbo.Notifications ADD CONSTRAINT CK_Notifications_Type CHECK (Type BETWEEN 1 AND 8);
END
GO
