/* =====================================================================
   Cinechive - 09_memories.sql
   Anı günlüğü: bir izleme kaydının özel ayrıntıları (kiminle, nerede, ruh hâli, not).
   Yalnızca kaydın sahibi görür; herkese açık log sorguları bu tabloyu okumaz.
     Mood: 1 neşeli, 2 sakin, 3 hüzünlü, 4 yorgun, 5 heyecanlı, 6 romantik, 7 nostaljik, 8 stresli
   Mevcut verilere dokunmaz; tekrar çalıştırılabilir.
   ===================================================================== */
USE Cinechive;
GO

IF OBJECT_ID('dbo.LogMemories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.LogMemories
    (
        LogId   INT           NOT NULL CONSTRAINT PK_LogMemories PRIMARY KEY,
        Company NVARCHAR(150) NULL,
        Place   NVARCHAR(100) NULL,
        Mood    TINYINT       NULL,
        Note    NVARCHAR(500) NULL,
        CONSTRAINT FK_LogMemories_Log FOREIGN KEY (LogId) REFERENCES dbo.DiaryLogs(LogId) ON DELETE CASCADE,
        CONSTRAINT CK_LogMemories_Mood CHECK (Mood BETWEEN 1 AND 8),
        CONSTRAINT CK_LogMemories_NotEmpty CHECK (Company IS NOT NULL OR Place IS NOT NULL OR Mood IS NOT NULL OR Note IS NOT NULL)
    );
END
GO
