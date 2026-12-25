create table ingestion.SourceFile
(
    SourceFileId    int            not null identity constraint PK_SourceFile primary key,
    Kind            varchar(20)    not null constraint CK_SourceFile_Kind check (Kind in ('Portfolios', 'CompanyRegister', 'CompanyForm', 'ReferenceForm')),
    FileName        varchar(60)    not null,
    -- Month (202611) or year (2026) that the file covers; empty when it has no period.
    Period          varchar(6)     not null,
    ETag            varchar(100)   null,
    LastModified    datetimeoffset(0) null,
    ContentHash     char(64)       not null,
    SizeInBytes     bigint         not null,
    BlobName        varchar(200)   not null,
    Status          varchar(10)    not null constraint CK_SourceFile_Status check (Status in ('Downloaded', 'Imported', 'Rejected')),
    RejectionReason nvarchar(400)  null,
    -- Which funds were followed when the file was read. Another list makes the file be read again.
    FundListHash    char(64)       null,
    DownloadedAt    datetime2(3)   not null constraint DF_SourceFile_DownloadedAt default sysutcdatetime(),
    ImportedAt      datetime2(3)   null,
    constraint UQ_SourceFile unique (FileName, ContentHash)
);
go
