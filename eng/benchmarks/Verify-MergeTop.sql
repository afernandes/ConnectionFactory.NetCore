-- Counterexample for the rejected TOP guard. Run with sqlcmd -b in a scratch database.
SET NOCOUNT ON;
SET XACT_ABORT ON;
CREATE TABLE #trama (id int, valor int);
CREATE UNIQUE CLUSTERED INDEX ix ON #trama(id);
DECLARE @h int;
EXEC sp_prepexec @h OUT, N'@id int, @v int', N'
    MERGE TOP (CASE WHEN EXISTS (
        SELECT 1 FROM tempdb.sys.indexes
        WHERE object_id=OBJECT_ID(''tempdb..#trama'') AND is_unique=1
          AND is_disabled=0 AND has_filter=0 AND is_hypothetical=0
          AND INDEX_COL(''tempdb..#trama'',index_id,1)=''id''
          AND INDEX_COL(''tempdb..#trama'',index_id,2) IS NULL
    ) THEN CAST(9223372036854775807 AS bigint) ELSE -1 END)
    #trama WITH (HOLDLOCK) t USING (VALUES (@id,@v)) s(id,valor) ON t.id=s.id
    WHEN MATCHED THEN UPDATE SET valor=s.valor
    WHEN NOT MATCHED THEN INSERT (id,valor) VALUES(s.id,s.valor);', 1,10;
DROP INDEX ix ON #trama;
CREATE CLUSTERED INDEX ix ON #trama(id);
DECLARE @err int=0, @state int=0;
BEGIN TRANSACTION;
    UPDATE #trama SET valor=11 WHERE id=1;
    BEGIN TRY
        EXEC sp_execute @h,2,20;
    END TRY
    BEGIN CATCH
        SELECT @err=ERROR_NUMBER(), @state=XACT_STATE();
    END CATCH;
    IF @@TRANCOUNT>0 ROLLBACK;
EXEC sp_unprepare @h;
IF @err<>127 OR @state<>-1 OR (SELECT COUNT(*) FROM #trama)<>1
    OR NOT EXISTS (SELECT 1 FROM #trama WHERE id=1 AND valor=10)
    THROW 50001,'Unexpected result for invalid index with XACT_ABORT ON.',1;
SELECT @err AS error_number, @state AS transaction_state;
DROP TABLE #trama;

-- TOP(0) is also unsafe. A zero-row MERGE can run INSERT/UPDATE triggers.
-- Keep the permanent table and trigger in one transaction and undo their DDL.
CREATE TABLE #audit(n int);
BEGIN TRANSACTION;
    CREATE TABLE dbo.TramaMergeTopProbe(id int, valor int);
    EXEC(N'CREATE TRIGGER dbo.TramaMergeTopAudit ON dbo.TramaMergeTopProbe
        AFTER INSERT,UPDATE AS BEGIN
            SET NOCOUNT ON;
            INSERT #audit SELECT COUNT(*) FROM inserted;
        END');
    MERGE TOP(CASE WHEN EXISTS(
        SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.TramaMergeTopProbe') AND is_unique=1
    ) THEN 1 ELSE 0 END)
    dbo.TramaMergeTopProbe WITH (HOLDLOCK) t USING (VALUES(1,2)) s(id,valor) ON t.id=s.id
    WHEN MATCHED THEN UPDATE SET valor=s.valor
    WHEN NOT MATCHED THEN INSERT(id,valor) VALUES(s.id,s.valor);
    DECLARE @calls int=(SELECT COUNT(*) FROM #audit), @rows int=(SELECT COUNT(*) FROM dbo.TramaMergeTopProbe);
ROLLBACK;
IF @calls<1 OR @rows<>0 THROW 50002,'Expected a trigger on the zero-row MERGE.',1;
SELECT @calls AS trigger_calls, @rows AS target_rows;
DROP TABLE #audit;
