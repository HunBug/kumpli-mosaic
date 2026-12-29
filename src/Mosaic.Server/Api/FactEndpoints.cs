using Dapper;
using Mosaic.Contracts;
using Mosaic.Core;
using Mosaic.Server.Facts;
using Npgsql;

namespace Mosaic.Server.Api;

public static class FactEndpoints
{
    private const string PersonColumns = "id as Id, uid as Uid, name as Name, kind as Kind";

    public static void MapFacts(this WebApplication app)
    {
        app.MapGet("/persons", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            return await conn.QueryAsync<PersonDto>(new CommandDefinition($"select {PersonColumns} from person order by name, id", cancellationToken: ct));
        });

        app.MapPost("/persons", async (CreatePersonRequest request, NpgsqlDataSource db, CancellationToken ct) =>
        {
            var name = request.Name?.Trim() ?? "";
            if (name.Length == 0) return Endpoints.Problem(400, "A person needs a name.");
            if (request.Kind is not ("person" or "pet")) return Endpoints.Problem(400, "The kind must be person or pet.");
            await using var conn = await db.OpenConnectionAsync(ct);
            var person = await conn.QuerySingleAsync<PersonDto>(new CommandDefinition(
                $"insert into person (name, kind) values (@name, @Kind) returning {PersonColumns}", new { name, request.Kind }, cancellationToken: ct));
            return Results.Created($"/persons/{person.Id}", person);
        });

        // A name is a label, not a fact: it can be corrected. Facts point at the person, whatever the name is.
        app.MapPut("/persons/{id:long}", async (long id, RenamePersonRequest request, NpgsqlDataSource db, CancellationToken ct) =>
        {
            var name = request.Name?.Trim() ?? "";
            if (name.Length == 0) return Endpoints.Problem(400, "A person needs a name.");
            await using var conn = await db.OpenConnectionAsync(ct);
            var person = await conn.QuerySingleOrDefaultAsync<PersonDto>(new CommandDefinition(
                $"update person set name = @name where id = @id returning {PersonColumns}", new { id, name }, cancellationToken: ct));
            return person is null ? Endpoints.Problem(404, "No such person.") : Results.Ok(person);
        });

        app.MapPost("/facts", async (CreateFactRequest request, FactStore facts, CancellationToken ct) =>
        {
            try
            {
                var fact = await facts.AddAsync(request, ct);
                return Results.Created($"/facts/{fact.Id}", fact);
            }
            catch (FactRefusedException e)
            {
                return Endpoints.Problem(e.Status, e.Message);
            }
        });

        // Undo: a new fact that takes the old one back. Nothing is removed.
        app.MapPost("/facts/{id:long}/withdraw", async (long id, string? by, FactStore facts, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var old = await conn.QuerySingleOrDefaultAsync<(long AssetId, string Kind)?>(new CommandDefinition(
                "select asset_id, kind from fact where id = @id", new { id }, cancellationToken: ct));
            if (old is not { } before) return Endpoints.Problem(404, "No such fact.");
            try
            {
                var fact = await facts.AddAsync(new CreateFactRequest(before.AssetId, before.Kind, FactAnswer.Withdrawn, Replaces: id, By: by), ct);
                return Results.Created($"/facts/{fact.Id}", fact);
            }
            catch (FactRefusedException e)
            {
                return Endpoints.Problem(e.Status, e.Message);
            }
        });

        app.MapGet("/assets/{id:long}/facts", async (long id, bool? history, FactStore facts, CancellationToken ct) =>
            await facts.ForAssetAsync(id, history ?? false, ct));

        // Brings back every fact from the plain files that this database does not hold. Safe to repeat.
        app.MapPost("/facts/restore", async (FactStore facts, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await facts.RestoreFromFilesAsync(ct));
            }
            catch (FactRefusedException e)
            {
                return Endpoints.Problem(e.Status, e.Message);
            }
        });
    }
}
