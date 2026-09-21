using Orcai.Application;
namespace Orcai.Infrastructure;

public sealed class CurrentTenant : ICurrentTenant { public Guid? BusinessId { get; set; } }
