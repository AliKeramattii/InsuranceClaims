:ON ERROR EXIT
SET NOCOUNT ON;

DECLARE @WindowsLogin sysname = CONCAT(
    CONVERT(nvarchar(128), SERVERPROPERTY('ComputerNamePhysicalNetBIOS')), N'\IC_Developer');
DECLARE @DatabaseName sysname = DB_NAME();
DECLARE @DatabaseId int = DB_ID();
DECLARE @PeerDatabaseName sysname = CASE @DatabaseName
    WHEN N'InsuranceClaims_Dev' THEN N'InsuranceClaims_Test'
    WHEN N'InsuranceClaims_Test' THEN N'InsuranceClaims_Dev'
END;
DECLARE @PeerDatabaseId int;
DECLARE @InstanceName nvarchar(128) = COALESCE(CONVERT(nvarchar(128), SERVERPROPERTY('InstanceName')), N'');
DECLARE @MajorVersion int = COALESCE(CONVERT(int, SERVERPROPERTY('ProductMajorVersion')), 0);
DECLARE @Edition nvarchar(128) = COALESCE(CONVERT(nvarchar(128), SERVERPROPERTY('Edition')), N'');

-- Authorized targets: ADR-243 (2019 Standard) or the development-only deviation ADR-248.
IF NOT (
        (@InstanceName = N'SQLSERVER2019' AND @MajorVersion = 15 AND @Edition LIKE N'Standard Edition%')
        OR (@InstanceName = N'SQLEXPRESS' AND @MajorVersion = 16 AND @Edition LIKE N'Express Edition%')
    )
    OR COALESCE(CONVERT(nvarchar(32), CONNECTIONPROPERTY('net_transport')), N'') <> N'Shared memory'
    OR COALESCE(CONVERT(nvarchar(32), CONNECTIONPROPERTY('auth_scheme')), N'') NOT IN (N'NTLM', N'KERBEROS')
    OR @DatabaseName NOT IN (N'InsuranceClaims_Dev', N'InsuranceClaims_Test')
    THROW 51100, 'Use Windows Authentication and encrypted Shared Memory on one authorized catalog.', 1;

IF ORIGINAL_LOGIN() <> @WindowsLogin OR SUSER_SNAME() <> @WindowsLogin
    OR USER_NAME() <> N'InsuranceClaims_Developer'
    OR NOT EXISTS (
        SELECT 1 FROM sys.database_principals
        WHERE principal_id = USER_ID() AND type = 'U' AND sid = SUSER_SID() AND default_schema_name = N'dbo'
    )
    OR COALESCE(IS_SRVROLEMEMBER(N'sysadmin'), 1) <> 0
    OR COALESCE(IS_ROLEMEMBER(N'db_owner'), 1) <> 0
    OR COALESCE(HAS_PERMS_BY_NAME(NULL, NULL, N'CONTROL SERVER'), 1) <> 0
    OR EXISTS (SELECT 1 FROM sys.login_token WHERE type = N'SERVER ROLE' AND name <> N'public')
    OR EXISTS (
        SELECT 1 FROM sys.fn_my_permissions(NULL, N'SERVER')
        WHERE permission_name NOT IN (N'CONNECT SQL', N'VIEW ANY DATABASE')
    )
    THROW 51101, 'The connection identity or effective server permissions are outside the dedicated account scope.', 1;

IF NOT EXISTS (
    SELECT 1 FROM sys.databases WHERE database_id = @DatabaseId AND compatibility_level = 150
        AND state = 0 AND is_read_only = 0 AND user_access = 0 AND source_database_id IS NULL
        AND is_trustworthy_on = 0 AND is_db_chaining_on = 0
        AND owner_sid IS NOT NULL AND owner_sid <> SUSER_SID()
)
    THROW 51102, 'Unexpected catalog status, isolation, ownership, or compatibility level.', 1;

SELECT @PeerDatabaseId = database_id
FROM sys.databases
WHERE name = @PeerDatabaseName AND database_id <> @DatabaseId AND compatibility_level = 150
    AND state = 0 AND is_read_only = 0 AND user_access = 0 AND source_database_id IS NULL
    AND is_trustworthy_on = 0 AND is_db_chaining_on = 0
    AND owner_sid IS NOT NULL AND owner_sid <> SUSER_SID();

IF @PeerDatabaseId IS NULL
    THROW 51106, 'The peer catalog is missing, not visible, or outside the expected isolation settings.', 1;

IF NOT EXISTS (
    SELECT 1 FROM sys.configurations
    WHERE name = N'cross db ownership chaining' AND CONVERT(int, value_in_use) = 0
)
    THROW 51105, 'Instance-level cross-database ownership chaining must be off.', 1;

DECLARE @UnexpectedDatabaseRoles table (RoleName sysname, RoleType sysname, TokenUsage sysname);
INSERT @UnexpectedDatabaseRoles (RoleName, RoleType, TokenUsage)
SELECT name, type, usage FROM sys.user_token
WHERE type IN (N'ROLE', N'DATABASE ROLE', N'APPLICATION ROLE') AND name <> N'public';

DECLARE @UnexpectedDatabasePermissions table (PermissionName sysname);
INSERT @UnexpectedDatabasePermissions (PermissionName)
SELECT permission_name FROM sys.fn_my_permissions(NULL, N'DATABASE')
WHERE permission_name NOT IN (
    N'CONNECT', N'CREATE TABLE', N'VIEW ANY COLUMN ENCRYPTION KEY DEFINITION',
    N'VIEW ANY COLUMN MASTER KEY DEFINITION'
);

DECLARE @CanCreateTable int = HAS_PERMS_BY_NAME(@DatabaseName, N'DATABASE', N'CREATE TABLE');
DECLARE @DboPermissions table (PermissionName sysname, EffectivePermission int, RequiredFor nvarchar(128));
INSERT @DboPermissions (PermissionName, EffectivePermission, RequiredFor)
SELECT required.PermissionName, HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', required.PermissionName), required.RequiredFor
FROM (VALUES
    (N'ALTER', N'Create tables in dbo and alter tables and indexes'),
    (N'SELECT', N'Read migration history and test data'),
    (N'INSERT', N'Record migrations and insert test data'),
    (N'UPDATE', N'Update rows during migrations or tests'),
    (N'DELETE', N'Remove migration history during rollback and delete test data'),
    (N'REFERENCES', N'Reference a parent table in a foreign key'),
    (N'VIEW DEFINITION', N'Inspect schema and object metadata')
) AS required(PermissionName, RequiredFor);

DECLARE @UnexpectedRoleCount int = (SELECT COUNT(*) FROM @UnexpectedDatabaseRoles);
DECLARE @UnexpectedPermissionCount int = (SELECT COUNT(*) FROM @UnexpectedDatabasePermissions);
DECLARE @CreateTableFailureCount int = CASE WHEN @CanCreateTable = 1 THEN 0 ELSE 1 END;
DECLARE @DboFailureCount int = (SELECT COUNT(*) FROM @DboPermissions WHERE COALESCE(EffectivePermission, 0) <> 1);

IF @UnexpectedRoleCount <> 0 OR @UnexpectedPermissionCount <> 0
    OR @CreateTableFailureCount <> 0 OR @DboFailureCount <> 0
BEGIN
    SELECT @DatabaseName AS DatabaseName, CheckName, FailureCount
    FROM (VALUES
        (1, N'DatabaseRoleToken', @UnexpectedRoleCount),
        (2, N'DatabasePermissionAllowlist', @UnexpectedPermissionCount),
        (3, N'DatabaseCreateTable', @CreateTableFailureCount),
        (4, N'DboSchemaPermissions', @DboFailureCount)
    ) AS diagnostic(CheckOrder, CheckName, FailureCount)
    ORDER BY CheckOrder;

    SELECT RoleName AS UnexpectedRoleName, RoleType, TokenUsage
    FROM @UnexpectedDatabaseRoles ORDER BY RoleName;

    SELECT @DatabaseName AS DatabaseName, PermissionName AS UnexpectedEffectiveDatabasePermission
    FROM @UnexpectedDatabasePermissions ORDER BY PermissionName;

    SELECT N'DATABASE' AS SecurableClass, @DatabaseName AS SecurableName, N'CREATE TABLE' AS PermissionName,
           @CanCreateTable AS EffectivePermission, 1 AS ExpectedPermission, N'Create migrated tables and migration history' AS RequiredFor
    UNION ALL
    SELECT N'SCHEMA', N'dbo', PermissionName, EffectivePermission, 1, RequiredFor
    FROM @DboPermissions
    ORDER BY SecurableClass, PermissionName;

    -- Check object-specific overrides only if the default history table is visible.
    IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
        SELECT N'OBJECT' AS SecurableClass, N'dbo.__EFMigrationsHistory' AS SecurableName, PermissionName,
               HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory', N'OBJECT', PermissionName) AS EffectivePermission
        FROM (VALUES (N'SELECT'), (N'INSERT'), (N'DELETE')) AS history(PermissionName)
        ORDER BY PermissionName;

    THROW 51103, 'Effective permission checks for table, index, foreign key and migration history failed.', 1;
END;

IF EXISTS (
    SELECT 1 FROM sys.databases
    WHERE database_id > 4 AND name NOT IN (N'InsuranceClaims_Dev', N'InsuranceClaims_Test')
        AND HAS_DBACCESS(name) = 1
)
    THROW 51104, 'The dedicated Windows identity can access another visible user database.', 1;

SELECT CONVERT(sysname, SERVERPROPERTY('ServerName')) AS ServerName,
       CONVERT(nvarchar(32), SERVERPROPERTY('ProductVersion')) AS ProductVersion,
       CONVERT(nvarchar(128), SERVERPROPERTY('Edition')) AS Edition,
       CONVERT(nvarchar(32), CONNECTIONPROPERTY('auth_scheme')) AS AuthScheme,
       ORIGINAL_LOGIN() AS OriginalLogin, USER_NAME() AS DatabaseUser,
       name AS DatabaseName, database_id AS DatabaseId,
       state_desc AS DatabaseState, compatibility_level AS CompatibilityLevel,
       IS_SRVROLEMEMBER(N'sysadmin') AS IsSysadmin,
       IS_ROLEMEMBER(N'db_owner') AS IsDbOwner,
       HAS_PERMS_BY_NAME(NULL, NULL, N'CONTROL SERVER') AS HasControlServer,
       is_db_chaining_on AS DatabaseChaining, is_trustworthy_on AS IsTrustworthy,
       1 AS MigrationPermissionsVerified, 0 AS OtherVisibleUserDbAccess,
       @PeerDatabaseName AS PeerDatabaseName, @PeerDatabaseId AS PeerDatabaseId,
       0 AS InstanceChaining
FROM sys.databases
WHERE database_id = @DatabaseId;
