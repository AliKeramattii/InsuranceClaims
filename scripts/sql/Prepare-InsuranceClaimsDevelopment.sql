:ON ERROR EXIT
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Apply bit = TRY_CONVERT(bit, N'$(Apply)');
DECLARE @WindowsLogin sysname = CONCAT(
    CONVERT(nvarchar(128), SERVERPROPERTY('ComputerNamePhysicalNetBIOS')), N'\IC_Developer');
DECLARE @Marker sysname = N'InsuranceClaims.Task031';
DECLARE @LoginSid varbinary(85);

IF @Apply IS NULL OR N'$(Apply)' NOT IN (N'0', N'1')
    THROW 51000, 'Use sqlcmd -v Apply=0 for preview or Apply=1 to provision.', 1;
DECLARE @InstanceName nvarchar(128) = COALESCE(CONVERT(nvarchar(128), SERVERPROPERTY('InstanceName')), N'');
DECLARE @MajorVersion int = COALESCE(CONVERT(int, SERVERPROPERTY('ProductMajorVersion')), 0);
DECLARE @Edition nvarchar(128) = COALESCE(CONVERT(nvarchar(128), SERVERPROPERTY('Edition')), N'');
-- Authorized targets: the 2019 Standard baseline (ADR-243), or the development-only
-- 2022 Express deviation (ADR-248). Both use compatibility level 150.
IF DB_NAME() <> N'master'
    OR NOT (
        (@InstanceName = N'SQLSERVER2019' AND @MajorVersion = 15 AND @Edition LIKE N'Standard Edition%')
        OR (@InstanceName = N'SQLEXPRESS' AND @MajorVersion = 16 AND @Edition LIKE N'Express Edition%')
    )
    OR COALESCE(CONVERT(nvarchar(32), CONNECTIONPROPERTY('net_transport')), N'') <> N'Shared memory'
    THROW 51001, 'Expected an authorized local instance (ADR-243 or ADR-248) over Shared Memory.', 1;
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) <> 0
    THROW 51002, 'Run in a new sqlcmd session with autocommit enabled.', 1;
IF ORIGINAL_LOGIN() = @WindowsLogin
    THROW 51010, 'Use the authorized SQL setup identity for provisioning, then verify as the developer.', 1;
IF NOT EXISTS (
    SELECT 1 FROM sys.configurations
    WHERE name = N'cross db ownership chaining' AND CONVERT(int, value_in_use) = 0
)
    THROW 51003, 'Instance-level cross-database ownership chaining must be off. No setting was changed.', 1;

IF @Apply = 1
BEGIN
    DECLARE @LockResult int;
    EXEC @LockResult = sys.sp_getapplock
        @Resource = N'InsuranceClaims.Task031.Provision', @LockMode = N'Exclusive',
        @LockOwner = N'Session', @LockTimeout = 5000;
    IF @LockResult < 0
        THROW 51004, 'Another provisioning session is active or the setup lock could not be acquired.', 1;
END;

SELECT @LoginSid = sid FROM sys.server_principals WHERE name = @WindowsLogin AND type = 'U';
SELECT
    CAST(IIF(@LoginSid IS NULL, 0, 1) AS bit) AS WindowsLoginExists,
    CAST(IIF(EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'InsuranceClaims_Developer'), 1, 0) AS bit)
        AS ExactNameServerPrincipalExists;

IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'InsuranceClaims_Developer')
    THROW 51005, 'An exact-name server principal already exists. Review its identity and effective permissions before provisioning.', 1;
IF EXISTS (
    SELECT 1 FROM sys.server_principals AS principal
    WHERE principal.name = @WindowsLogin AND (
        principal.type <> 'U' OR principal.is_disabled = 1
        OR EXISTS (
            SELECT 1 FROM sys.server_role_members WHERE member_principal_id = principal.principal_id
        )
        OR EXISTS (
            SELECT 1 FROM sys.server_permissions
            WHERE grantee_principal_id = principal.principal_id
                AND NOT (class = 100 AND permission_name = N'CONNECT SQL' AND state = 'G')
        )
    )
)
    THROW 51006, 'The existing Windows login is disabled, has a conflicting type, or has server-level roles or permissions.', 1;

DECLARE @Targets table (DatabaseName sysname PRIMARY KEY);
INSERT @Targets VALUES (N'InsuranceClaims_Dev'), (N'InsuranceClaims_Test');

SELECT target.DatabaseName, IIF(db.database_id IS NULL, 'Missing', 'Exists') AS CatalogStatus,
       db.compatibility_level AS CompatibilityLevel
FROM @Targets AS target
LEFT JOIN sys.databases AS db ON db.name = target.DatabaseName
ORDER BY target.DatabaseName;

DECLARE @DatabaseName sysname;
DECLARE @Sql nvarchar(max);
DECLARE @Checked bit;
DECLARE targets CURSOR LOCAL FAST_FORWARD FOR SELECT DatabaseName FROM @Targets ORDER BY DatabaseName;
OPEN targets;
FETCH NEXT FROM targets INTO @DatabaseName;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF DB_ID(@DatabaseName) IS NOT NULL
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM sys.databases WHERE name = @DatabaseName
                AND state = 0 AND is_read_only = 0 AND user_access = 0 AND source_database_id IS NULL
                AND is_trustworthy_on = 0 AND is_db_chaining_on = 0
                AND owner_sid IS NOT NULL AND (@LoginSid IS NULL OR owner_sid <> @LoginSid)
        )
            THROW 51007, 'An existing target has an incompatible state, owner, or isolation setting. Review it before any change.', 1;

        SET @Checked = 0;
        SET @Sql = N'USE ' + QUOTENAME(@DatabaseName) + N';
            IF EXISTS (
                SELECT 1 FROM sys.extended_properties
                WHERE class = 0 AND name = @Marker AND TRY_CONVERT(nvarchar(128), value) = DB_NAME()
            )
                SET @Checked = 1;
            IF EXISTS (
                SELECT 1 FROM sys.database_principals
                WHERE name = N''InsuranceClaims_Developer''
                    AND (sid <> @LoginSid OR @LoginSid IS NULL OR type <> ''U'' OR default_schema_name <> N''dbo'')
            )
                SET @Checked = 0;';
        EXEC sys.sp_executesql @Sql, N'@Marker sysname, @LoginSid varbinary(85), @Checked bit OUTPUT',
            @Marker = @Marker, @LoginSid = @LoginSid, @Checked = @Checked OUTPUT;
        IF @Checked <> 1
            THROW 51008, 'An existing target lacks the provisioning marker or has a conflicting database user. Confirm ownership and independence first.', 1;
    END;
    FETCH NEXT FROM targets INTO @DatabaseName;
END;
CLOSE targets;

IF @Apply = 1
BEGIN
    IF @LoginSid IS NULL
    BEGIN
        SET @Sql = N'CREATE LOGIN ' + QUOTENAME(@WindowsLogin) + N' FROM WINDOWS;';
        EXEC sys.sp_executesql @Sql;
        SELECT @LoginSid = sid FROM sys.server_principals WHERE name = @WindowsLogin AND type = 'U';
    END;

    OPEN targets;
    FETCH NEXT FROM targets INTO @DatabaseName;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        IF DB_ID(@DatabaseName) IS NULL
        BEGIN
            SET @Sql = N'CREATE DATABASE ' + QUOTENAME(@DatabaseName) + N';';
            EXEC sys.sp_executesql @Sql;
            IF NOT EXISTS (
                SELECT 1 FROM sys.databases WHERE name = @DatabaseName
                    AND is_trustworthy_on = 0 AND is_db_chaining_on = 0
                    AND owner_sid IS NOT NULL AND owner_sid <> @LoginSid
            )
                THROW 51011, 'The new database failed the isolation or ownership check.', 1;
            SET @Sql = N'USE ' + QUOTENAME(@DatabaseName) + N';
                IF EXISTS (SELECT 1 FROM sys.objects WHERE is_ms_shipped = 0)
                    OR EXISTS (SELECT 1 FROM sys.database_principals WHERE principal_id > 4 AND type IN (''S'', ''U'', ''G''))
                    THROW 51009, ''The new database inherited user objects or principals. Inspect the target before granting access.'', 1;
                EXEC sys.sp_addextendedproperty @name = @Marker, @value = @DatabaseName;';
            EXEC sys.sp_executesql @Sql, N'@Marker sysname, @DatabaseName sysname', @Marker, @DatabaseName;
        END;

        IF EXISTS (SELECT 1 FROM sys.databases WHERE name = @DatabaseName AND compatibility_level <> 150)
        BEGIN
            SET @Sql = N'ALTER DATABASE ' + QUOTENAME(@DatabaseName) + N' SET COMPATIBILITY_LEVEL = 150;';
            EXEC sys.sp_executesql @Sql;
        END;

        SET @Sql = N'USE ' + QUOTENAME(@DatabaseName) + N';
            BEGIN TRANSACTION;
            IF USER_ID(N''InsuranceClaims_Developer'') IS NULL
                CREATE USER [InsuranceClaims_Developer] FOR LOGIN ' + QUOTENAME(@WindowsLogin) + N' WITH DEFAULT_SCHEMA = [dbo];
            DECLARE @DeveloperPrincipalId int = USER_ID(N''InsuranceClaims_Developer'');
            -- Remove the legacy database grant before setting the dbo schema permissions.
            IF EXISTS (
                SELECT 1 FROM sys.database_permissions
                WHERE class = 0 AND major_id = 0 AND grantee_principal_id = @DeveloperPrincipalId
                    AND permission_name = N''VIEW DEFINITION'' AND state IN (''G'', ''W'')
            )
            BEGIN
                REVOKE VIEW DEFINITION FROM [InsuranceClaims_Developer];
                IF EXISTS (
                    SELECT 1 FROM sys.database_permissions
                    WHERE class = 0 AND major_id = 0 AND grantee_principal_id = @DeveloperPrincipalId
                        AND permission_name = N''VIEW DEFINITION'' AND state IN (''G'', ''W'')
                )
                    THROW 51012, ''A direct database-level VIEW DEFINITION grant is still present. Review its grantor.'', 1;
            END;
            GRANT CONNECT, CREATE TABLE TO [InsuranceClaims_Developer];
            GRANT ALTER, SELECT, INSERT, UPDATE, DELETE, REFERENCES, VIEW DEFINITION
                ON SCHEMA::[dbo] TO [InsuranceClaims_Developer];
            COMMIT TRANSACTION;';
        EXEC sys.sp_executesql @Sql;

        FETCH NEXT FROM targets INTO @DatabaseName;
    END;
    CLOSE targets;
    EXEC sys.sp_releaseapplock @Resource = N'InsuranceClaims.Task031.Provision', @LockOwner = N'Session';
END;
DEALLOCATE targets;

SELECT target.DatabaseName, db.compatibility_level AS CompatibilityLevel,
       IIF(@Apply = 1, 'Prepared', 'Preview') AS Mode
FROM @Targets AS target
LEFT JOIN sys.databases AS db ON db.name = target.DatabaseName
ORDER BY target.DatabaseName;
