using Asp.Versioning;
using Dapper;
using GSS.Api.Controllers;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Infrastructure.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GSS.IntegrationTests.Fixtures;

/// <summary>
/// Test-only create endpoints for <see cref="IdempotentAttribute"/>: they insert into <c>dbo.idempotency_probe</c> on the
/// Unit of Work transaction's connection, so a test sees the write commit or roll back with the stored response.
/// Added as an application part by <see cref="WebAppFactory"/>.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/test-probe-creates")]
public sealed class IdempotencyProbeController(IDapperTransactionManager transactionManager, IDapperConnectionFactory connectionFactory) : ApiControllerBase
{
    public const string Path = "/api/v1/test-probe-creates";

    public const string TableDdl = "IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[idempotency_probe]') AND type IN ('U')) BEGIN CREATE TABLE [dbo].[idempotency_probe] ([name] NVARCHAR(255) PRIMARY KEY) END;";

    private const string InsertSql = @"MERGE INTO [dbo].[idempotency_probe] AS target USING (SELECT @Name AS [name]) AS source ON target.[name] = source.[name] WHEN NOT MATCHED THEN INSERT ([name]) VALUES (source.[name]);";

    /// <summary>Creates one probe row.</summary>
    [HttpPost]
    [Idempotent]
    [ProducesResponseType(typeof(Response<ProbeCreateDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<ProbeCreateDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<ProbeCreateDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<ProbeCreateDto>>> Create([FromBody] ProbeCreateDto dto, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            return BadRequestResponse<ProbeCreateDto>("Name is required.");
        }

        if (await InsertAsync(dto.Name, cancellationToken) == 0)
        {
            return ConflictResponse<ProbeCreateDto>("Name is in use.");
        }

        return CreatedAtAction(nameof(Create), new { }, Response<ProbeCreateDto>.Success(dto, "Created"));
    }

    /// <summary>Creates several probe rows.</summary>
    [HttpPost("batch")]
    [Idempotent]
    [ProducesResponseType(typeof(Response<IReadOnlyList<ProbeCreateDto>>), StatusCodes.Status201Created)]
    public async Task<ActionResult<Response<IReadOnlyList<ProbeCreateDto>>>> CreateBatch(
        [FromBody] ProbeCreateDto[] dtos, CancellationToken cancellationToken)
    {
        foreach (var dto in dtos)
        {
            await InsertAsync(dto.Name, cancellationToken);
        }

        return CreatedResponse<IReadOnlyList<ProbeCreateDto>>(dtos, "Created");
    }

    private async Task<int> InsertAsync(string name, CancellationToken cancellationToken)
    {
        // With a key: inside the filter's transaction, so the write commits with the stored response. Without one: a connection of its own.
        var transaction = transactionManager.GetCurrentTransaction();
        if (transaction?.Connection is null)
        {
            await using var connection = connectionFactory.CreateWriteConnection();
            await connection.OpenAsync(cancellationToken);
            return await connection.ExecuteAsync(new CommandDefinition(InsertSql, new { Name = name }, cancellationToken: cancellationToken));
        }

        using (transactionManager.EnterCommand())
        {
            return await transaction.Connection.ExecuteAsync(
                new CommandDefinition(InsertSql, new { Name = name }, transaction, cancellationToken: cancellationToken));
        }
    }
}

/// <summary>Body of <see cref="IdempotencyProbeController"/>.</summary>
public sealed record ProbeCreateDto
{
    public string Name { get; init; } = "";
}
