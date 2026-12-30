/* =====================================================================
   Cinechive - 04_tmdb.sql
   Films tablosuna TMDB film kimliği (TmdbId) eklenir. Bu kimlik sayesinde
   film detayında oyuncular ve fragman TMDB'den gösterilir.
   Boş (NULL) olabilir; doluysa iki film aynı TMDB kimliğini alamaz.
   Mevcut verilere dokunmaz; tekrar çalıştırılabilir.
   ===================================================================== */
USE Cinechive;
GO

IF COL_LENGTH('dbo.Films', 'TmdbId') IS NULL
BEGIN
    ALTER TABLE dbo.Films ADD TmdbId INT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Films_TmdbId' AND object_id = OBJECT_ID('dbo.Films'))
BEGIN
    -- Filtrelenmiş benzersiz indeks: NULL'lar serbest, dolu değerler tekil
    CREATE UNIQUE INDEX UX_Films_TmdbId ON dbo.Films (TmdbId) WHERE TmdbId IS NOT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Films_TmdbId')
BEGIN
    ALTER TABLE dbo.Films ADD CONSTRAINT CK_Films_TmdbId CHECK (TmdbId IS NULL OR TmdbId > 0);
END
GO
