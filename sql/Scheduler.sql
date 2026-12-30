SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE TABLE dbo.tenant (
    id                UNIQUEIDENTIFIER NOT NULL
                      CONSTRAINT pk_tenant PRIMARY KEY,
    name              NVARCHAR(200)    NOT NULL,
    connection_string NVARCHAR(250)    NOT NULL
);
GO

CREATE TABLE dbo.tenant_schedule (
    tenant_id    UNIQUEIDENTIFIER NOT NULL,
    worker_slot  INT              NOT NULL
                 CONSTRAINT df_schedule_slot DEFAULT 1,
    next_due_at  DATETIME2(3)     NOT NULL
                 CONSTRAINT df_schedule_due DEFAULT SYSUTCDATETIME(),
    idle_seconds INT              NOT NULL
                 CONSTRAINT df_schedule_idle DEFAULT 0,
    leased_by    VARCHAR(128)     NULL,
    lease_until  DATETIME2(3)     NULL,
    CONSTRAINT fk_tenant_schedule_tenant FOREIGN KEY (tenant_id)
        REFERENCES dbo.tenant (id),
    CONSTRAINT pk_tenant_schedule PRIMARY KEY (tenant_id, worker_slot)
);

CREATE INDEX ix_schedule_due ON dbo.tenant_schedule (next_due_at);
GO

CREATE OR ALTER PROCEDURE dbo.schedule_claim
    @worker VARCHAR(128),
    @lease_seconds INT = 240
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @tenant_id   UNIQUEIDENTIFIER,
            @worker_slot INT;

    WITH due AS (
        SELECT TOP (1) *
        FROM dbo.tenant_schedule WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE next_due_at <= SYSUTCDATETIME()
          AND (lease_until IS NULL OR lease_until < SYSUTCDATETIME())
        ORDER BY next_due_at
    )
    UPDATE due
    SET @tenant_id   = tenant_id,
        @worker_slot = worker_slot,
        leased_by    = @worker,
        lease_until  = DATEADD(SECOND, @lease_seconds, SYSUTCDATETIME());

    SELECT @tenant_id AS tenant_id,
           @worker_slot AS worker_slot,
           name,
           connection_string
    FROM dbo.tenant
    WHERE id = @tenant_id;
END
GO

CREATE OR ALTER PROCEDURE dbo.schedule_release
    @tenant_id UNIQUEIDENTIFIER,
    @worker_slot INT,
    @worker VARCHAR(128),
    @rows INT,
    @batch_size INT = 100,
    @failed BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE s
    SET idle_seconds = v.wait,
        next_due_at  = DATEADD(SECOND, v.wait, SYSUTCDATETIME()),
        leased_by    = NULL,
        lease_until  = NULL
    FROM dbo.tenant_schedule s
    CROSS APPLY (VALUES (CASE
        WHEN @failed = 1 THEN
            CASE WHEN s.idle_seconds < 15 THEN 30
                 WHEN s.idle_seconds >= 150 THEN 300
                 ELSE s.idle_seconds * 2 END
        WHEN @rows = @batch_size THEN 0
        WHEN @rows > 0 THEN 5
        WHEN s.idle_seconds = 0 THEN 5
        WHEN s.idle_seconds >= 30 THEN 60
        ELSE s.idle_seconds * 2 END)) v(wait)
    WHERE s.tenant_id = @tenant_id
      AND s.worker_slot = @worker_slot
      AND s.leased_by = @worker;
END
GO