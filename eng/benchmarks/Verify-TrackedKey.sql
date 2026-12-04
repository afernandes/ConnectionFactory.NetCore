-- Run only in a scratch database with Change Tracking already enabled.
SET NOCOUNT ON;
SET XACT_ABORT OFF;
IF OBJECT_ID('dbo.TramaTrackedProof') IS NOT NULL THROW 50001,'Table already exists',1;
CREATE TABLE dbo.TramaTrackedProof(id int NOT NULL, valor int NOT NULL,
    CONSTRAINT PK_TramaTrackedProof PRIMARY KEY NONCLUSTERED(id));
BEGIN TRY
    ALTER TABLE dbo.TramaTrackedProof ENABLE CHANGE_TRACKING;
    DECLARE @h int;
    EXEC sp_prepexec @h OUT, N'@id int, @valor int', N'
        MERGE dbo.TramaTrackedProof WITH (HOLDLOCK) t
        USING (SELECT @id,@valor WHERE NOT EXISTS (
            SELECT 1 FROM CHANGETABLE(VERSION dbo.TramaTrackedProof,(id),(@id)) ct WHERE 1=0
        )) s(id,valor) ON t.id=s.id
        WHEN MATCHED THEN UPDATE SET valor=s.valor
        WHEN NOT MATCHED THEN INSERT (id,valor) VALUES (s.id,s.valor);', 1,10;
    EXEC sp_execute @h,1,11;
    BEGIN TRY
        ALTER INDEX PK_TramaTrackedProof ON dbo.TramaTrackedProof DISABLE;
        THROW 50002,'Disabled the primary key',1;
    END TRY BEGIN CATCH
        IF ERROR_NUMBER()<>10608 THROW;
    END CATCH;
    ALTER TABLE dbo.TramaTrackedProof DISABLE CHANGE_TRACKING;
    BEGIN TRY
        EXEC sp_execute @h,2,22;
        THROW 50003,'Accepted disabled change tracking',1;
    END TRY BEGIN CATCH
        IF ERROR_NUMBER()<>22105 THROW;
    END CATCH;
    ALTER TABLE dbo.TramaTrackedProof DROP CONSTRAINT PK_TramaTrackedProof;
    ALTER TABLE dbo.TramaTrackedProof ADD CONSTRAINT PK_TramaTrackedProof PRIMARY KEY NONCLUSTERED(valor);
    ALTER TABLE dbo.TramaTrackedProof ENABLE CHANGE_TRACKING;
    BEGIN TRY
        EXEC sp_execute @h,1,12;
        THROW 50004,'Accepted replaced key',1;
    END TRY BEGIN CATCH
        IF ERROR_NUMBER()<>22111 THROW;
    END CATCH;
    ALTER TABLE dbo.TramaTrackedProof DISABLE CHANGE_TRACKING;
    ALTER TABLE dbo.TramaTrackedProof DROP CONSTRAINT PK_TramaTrackedProof;
    ALTER TABLE dbo.TramaTrackedProof ADD CONSTRAINT PK_TramaTrackedProof PRIMARY KEY(id,valor);
    ALTER TABLE dbo.TramaTrackedProof ENABLE CHANGE_TRACKING;
    BEGIN TRY
        EXEC sp_execute @h,2,22;
        THROW 50006,'Accepted incomplete key',1;
    END TRY BEGIN CATCH
        IF ERROR_NUMBER()<>22110 THROW;
    END CATCH;
    IF (SELECT COUNT(*) FROM dbo.TramaTrackedProof)<>1 OR
        NOT EXISTS (SELECT 1 FROM dbo.TramaTrackedProof WHERE id=1 AND valor=11)
        THROW 50005,'Unexpected data after schema changes',1;
    ALTER TABLE dbo.TramaTrackedProof DISABLE CHANGE_TRACKING;
    ALTER TABLE dbo.TramaTrackedProof DROP CONSTRAINT PK_TramaTrackedProof;
    ALTER TABLE dbo.TramaTrackedProof ADD CONSTRAINT PK_TramaTrackedProof PRIMARY KEY(id);
    ALTER TABLE dbo.TramaTrackedProof ENABLE CHANGE_TRACKING;
    EXEC sp_execute @h,1,13;
    IF NOT EXISTS (SELECT 1 FROM dbo.TramaTrackedProof WHERE id=1 AND valor=13)
        THROW 50007,'Restored key not usable',1;
    EXEC sp_unprepare @h;
END TRY
BEGIN CATCH
    DROP TABLE dbo.TramaTrackedProof;
    THROW;
END CATCH;
DROP TABLE dbo.TramaTrackedProof;
