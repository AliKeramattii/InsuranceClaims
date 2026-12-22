# Read-only SQL statistics for one local synthetic review database. Prints JSON.
# Accepts only (localdb)\MSSQLLocalDB and a name created by Start-VisualReview. Never reads data rows.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Database)

$ErrorActionPreference = 'Stop'
if ($Database -notmatch '^InsuranceClaims_Review_[0-9a-f]{32}$') { throw 'Only InsuranceClaims_Review_<32 hex> databases are allowed.' }
$connection = New-Object System.Data.SqlClient.SqlConnection 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true'
$connection.Open()
try {
    $command = $connection.CreateCommand()
    # Plans are attributed to a database by plan attribute, because sp_executesql text has no dbid.
    $command.CommandText = @'
SELECT CONVERT(varchar(20), qs.query_hash, 1) AS hash,
       SUM(qs.execution_count) AS executions,
       SUM(qs.total_elapsed_time) AS elapsedMicroseconds,
       SUM(qs.total_worker_time) AS cpuMicroseconds,
       SUM(qs.total_logical_reads) AS logicalReads,
       MAX(qs.max_elapsed_time) AS maxElapsedMicroseconds,
       MIN(LEFT(REPLACE(REPLACE(st.text, CHAR(13), ' '), CHAR(10), ' '), 160)) AS sample
FROM sys.dm_exec_query_stats AS qs
CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) AS st
CROSS APPLY (SELECT CONVERT(int, pa.value) AS dbid FROM sys.dm_exec_plan_attributes(qs.plan_handle) AS pa WHERE pa.attribute = 'dbid') AS a
WHERE a.dbid = DB_ID(@database)
GROUP BY qs.query_hash
'@
    [void]$command.Parameters.AddWithValue('@database', $Database)
    $reader = $command.ExecuteReader()
    $rows = @()
    while ($reader.Read()) {
        $rows += [ordered]@{
            hash = $reader.GetString(0); executions = [long]$reader.GetValue(1); elapsedMicroseconds = [long]$reader.GetValue(2)
            cpuMicroseconds = [long]$reader.GetValue(3); logicalReads = [long]$reader.GetValue(4)
            maxElapsedMicroseconds = [long]$reader.GetValue(5); sample = $reader.GetString(6)
        }
    }
    $reader.Close()
    ConvertTo-Json -InputObject @($rows) -Depth 3 -Compress
}
finally { $connection.Close() }
