-- Illustrative recreation. Requires SQL Server 2016 SP1+, compatibility level 130+.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE TABLE dbo.event_type (
    event_type_id TINYINT     NOT NULL
                  CONSTRAINT pk_event_type PRIMARY KEY,
    name          VARCHAR(50) NOT NULL
                  CONSTRAINT uq_event_type_name UNIQUE
);

INSERT INTO dbo.event_type (event_type_id, name)
VALUES
    (1, 'PackageCompleted'),
    (2, 'PackageVoided');
GO

CREATE TABLE dbo.billing_outbox (
    event_id        UNIQUEIDENTIFIER NOT NULL
                    CONSTRAINT pk_billing_outbox PRIMARY KEY NONCLUSTERED,
    seq             BIGINT           IDENTITY(1,1) NOT NULL,
    shipment_id     UNIQUEIDENTIFIER NOT NULL,
    package_id      UNIQUEIDENTIFIER NOT NULL,
    event_type      TINYINT          NOT NULL
                    CONSTRAINT fk_outbox_event_type
                    REFERENCES dbo.event_type (event_type_id),
    schema_version  INT              NOT NULL,
    payload         NVARCHAR(MAX)    NOT NULL
                    CONSTRAINT ck_outbox_payload CHECK (ISJSON(payload) = 1),
    occurred_at     DATETIME2(3)     NOT NULL,
    created_at      DATETIME2(3)     NOT NULL
                    CONSTRAINT df_outbox_created DEFAULT SYSUTCDATETIME(),
    claim_id        UNIQUEIDENTIFIER NULL,
    claimed_until   DATETIME2(3)     NULL,
    published_at    DATETIME2(3)     NULL,
    failed_at       DATETIME2(3)     NULL,
    attempts        INT              NOT NULL
                    CONSTRAINT df_outbox_attempts DEFAULT 0,
    next_attempt_at DATETIME2(3)     NULL,
    last_error      NVARCHAR(2000)   NULL,
    CONSTRAINT uq_outbox_event UNIQUE (shipment_id, package_id, event_type)
);

CREATE UNIQUE CLUSTERED INDEX cx_outbox_seq ON dbo.billing_outbox (seq);

CREATE INDEX ix_outbox_pending ON dbo.billing_outbox (seq)
    INCLUDE (claimed_until, next_attempt_at)
    WHERE published_at IS NULL
      AND failed_at IS NULL;

CREATE INDEX ix_outbox_published ON dbo.billing_outbox (published_at)
    WHERE published_at IS NOT NULL;
GO

CREATE OR ALTER PROCEDURE dbo.outbox_claim
    @claim_id UNIQUEIDENTIFIER,
    @batch_size INT = 100,
    @lease_seconds INT = 180
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @claimed TABLE (event_id UNIQUEIDENTIFIER PRIMARY KEY);

    WITH batch AS (
        SELECT TOP (@batch_size)
               seq,
               event_id,
               claim_id,
               claimed_until,
               next_attempt_at
        FROM dbo.billing_outbox WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE published_at IS NULL
          AND failed_at IS NULL
          AND (claimed_until IS NULL OR claimed_until < SYSUTCDATETIME())
          AND (next_attempt_at IS NULL OR next_attempt_at <= SYSUTCDATETIME())
        ORDER BY seq
    )
    UPDATE batch
    SET claim_id      = @claim_id,
        claimed_until = DATEADD(SECOND, @lease_seconds, SYSUTCDATETIME())
    OUTPUT inserted.event_id INTO @claimed;

    SELECT o.event_id,
           o.shipment_id,
           o.package_id,
           t.name AS event_type,
           o.schema_version,
           o.payload,
           o.occurred_at
    FROM @claimed c
    JOIN dbo.billing_outbox o ON o.event_id = c.event_id
    JOIN dbo.event_type t ON t.event_type_id = o.event_type
    ORDER BY o.seq;
END
GO

-- @results: [{"id":"...","success":true,"permanent":false,"error":null}]
CREATE OR ALTER PROCEDURE dbo.outbox_apply_results
    @claim_id UNIQUEIDENTIFIER,
    @results NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE o
    SET published_at    = CASE WHEN r.success = 1 THEN SYSUTCDATETIME() END,
        failed_at       = CASE WHEN r.success = 0 AND r.permanent = 1
                               THEN SYSUTCDATETIME() END,
        attempts        = o.attempts + 1,
        next_attempt_at = CASE WHEN r.success = 0
                               THEN DATEADD(SECOND,
                                    POWER(2, IIF(o.attempts < 10, o.attempts, 10)),
                                    SYSUTCDATETIME()) END,
        last_error      = LEFT(r.error, 2000),
        claim_id        = NULL,
        claimed_until   = NULL
    FROM dbo.billing_outbox o
    JOIN OPENJSON(@results) WITH (
        id        UNIQUEIDENTIFIER,
        success   BIT,
        permanent BIT,
        error     NVARCHAR(MAX)
    ) r ON r.id = o.event_id
    WHERE o.claim_id = @claim_id;
END
GO