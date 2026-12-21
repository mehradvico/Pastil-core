/* Pastil plan diagnostics */
-- Run in the application database to compare grants and plans after release.
-- Viewing the server DMVs requires the corresponding server-state permission.
SET NOCOUNT ON;

SELECT TOP (20)
    r.wait_type,
    r.wait_time AS wait_ms,
    r.dop,
    CONVERT(varchar(18), r.query_hash, 1) AS query_hash,
    g.required_memory_kb,
    g.requested_memory_kb,
    g.granted_memory_kb,
    g.max_used_memory_kb,
    t.text AS batch_text
FROM sys.dm_exec_query_memory_grants AS g
JOIN sys.dm_exec_requests AS r
    ON r.session_id = g.session_id AND r.request_id = g.request_id
OUTER APPLY sys.dm_exec_sql_text(g.sql_handle) AS t
WHERE r.database_id = DB_ID() AND r.session_id <> @@SPID
ORDER BY g.requested_memory_kb DESC
OPTION (MAXDOP 1);

WITH recent AS
(
    SELECT TOP (30) qs.*, t.text AS batch_text
    FROM sys.dm_exec_query_stats AS qs
    CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) AS t
    WHERE t.text LIKE N'%-- Pastil.%'
        AND t.text NOT LIKE N'%/* Pastil plan diagnostics */%'
        AND qs.last_execution_time >= DATEADD(hour, -24, GETDATE())
        AND EXISTS
        (
            SELECT 1
            FROM sys.dm_exec_plan_attributes(qs.plan_handle) AS a
            WHERE a.attribute = N'dbid' AND TRY_CONVERT(int, a.value) = DB_ID()
        )
    ORDER BY qs.last_execution_time DESC
)
SELECT
    CONVERT(varchar(18), r.query_hash, 1) AS query_hash,
    CONVERT(varchar(18), r.query_plan_hash, 1) AS plan_hash,
    r.execution_count,
    r.last_execution_time,
    r.last_elapsed_time / 1000.0 AS last_elapsed_ms,
    r.last_logical_reads,
    r.last_grant_kb,
    r.last_used_grant_kb,
    r.max_grant_kb,
    r.last_spills,
    r.batch_text,
    TRY_CONVERT(xml, cached.query_plan) AS cached_statement_plan,
    runtime.query_plan AS last_runtime_plan
FROM recent AS r
OUTER APPLY sys.dm_exec_text_query_plan(r.plan_handle, r.statement_start_offset, r.statement_end_offset) AS cached
OUTER APPLY sys.dm_exec_query_plan_stats(r.plan_handle) AS runtime
ORDER BY r.last_execution_time DESC
OPTION (MAXDOP 1);

-- Query Store retains waits independently of the current plan cache.
SELECT
    CONVERT(varchar(18), q.query_hash, 1) AS query_hash,
    p.plan_id,
    w.execution_type_desc,
    SUM(w.total_query_wait_time_ms) AS memory_wait_ms,
    MAX(w.max_query_wait_time_ms) AS max_memory_wait_ms
FROM sys.query_store_query AS q
JOIN sys.query_store_query_text AS t ON t.query_text_id = q.query_text_id
JOIN sys.query_store_plan AS p ON p.query_id = q.query_id
JOIN sys.query_store_wait_stats AS w ON w.plan_id = p.plan_id
JOIN sys.query_store_runtime_stats_interval AS i ON i.runtime_stats_interval_id = w.runtime_stats_interval_id
WHERE i.end_time >= DATEADD(hour, -24, SYSUTCDATETIME())
    AND w.wait_category_desc = N'Memory'
    AND (q.query_hash IN (0x4F09F07E714EFCA0, 0x50E356E68E45D5E8, 0xBA0D5306B04E248E, 0x6F0E5701CDE5F6ED)
        OR t.query_sql_text LIKE N'%-- Pastil.%')
    AND t.query_sql_text NOT LIKE N'%/* Pastil plan diagnostics */%'
GROUP BY q.query_hash, p.plan_id, w.execution_type_desc
ORDER BY memory_wait_ms DESC
OPTION (MAXDOP 1);
