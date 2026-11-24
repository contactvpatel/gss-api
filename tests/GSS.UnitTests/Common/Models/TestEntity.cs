using GSS.Core.Entities;

namespace GSS.UnitTests.Common.Models;

public sealed class TestEntity : EntityBase
{
    public override int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}
