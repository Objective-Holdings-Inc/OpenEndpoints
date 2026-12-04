using OpenEndpoints.Abstractions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Abstractions.Tests;

public sealed class OutcomeStatusTests
{
    [Test]
    public async Task NamedOutcomesCarryTheirStatusCodes()
    {
        await Assert.That(new BadRequest().Status).IsEqualTo(400);
        await Assert.That(new Unauthorized().Status).IsEqualTo(401);
        await Assert.That(new Forbidden().Status).IsEqualTo(403);
        await Assert.That(new NotFound().Status).IsEqualTo(404);
        await Assert.That(new RequestTimeout().Status).IsEqualTo(408);
        await Assert.That(new Conflict("id").Status).IsEqualTo(409);
        await Assert.That(new UnprocessableEntity().Status).IsEqualTo(422);
        await Assert
            .That(
                new ValidationError(
                    new Dictionary<string, string[]>(StringComparer.Ordinal) { ["n"] = ["x"] }
                ).Status
            )
            .IsEqualTo(422);
        await Assert.That(new TooManyRequests().Status).IsEqualTo(429);
        await Assert.That(new InternalServerError().Status).IsEqualTo(500);
    }
}
