/* =====================================================================
   Cinechive - 05_goals.sql
   Yıllık izleme hedefi: her kullanıcı her yıl için tek hedef (kaç log).
   Rozetler ayrı tabloda tutulmaz; mevcut verilerden SQL ile hesaplanır.
   Mevcut verilere dokunmaz; tekrar çalıştırılabilir.
   ===================================================================== */
USE Cinechive;
GO

IF OBJECT_ID('dbo.UserGoals', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserGoals
    (
        UserId      INT          NOT NULL,
        GoalYear    SMALLINT     NOT NULL,
        TargetCount INT          NOT NULL,
        UpdatedAt   DATETIME2(0) NOT NULL CONSTRAINT DF_UserGoals_UpdatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_UserGoals PRIMARY KEY (UserId, GoalYear),
        CONSTRAINT FK_UserGoals_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        CONSTRAINT CK_UserGoals_Target CHECK (TargetCount BETWEEN 1 AND 1000),
        CONSTRAINT CK_UserGoals_Year CHECK (GoalYear BETWEEN 1900 AND 2100)
    );
END
GO
