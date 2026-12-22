using NetForge.Server.Data;
using NetForge.Server.Platform.Features;

namespace NetForge.Server.Features.Comments;

/// <summary>
/// A kind of record people can discuss: the <c>EntityType</c> its comments are keyed by, the permission it
/// takes to read one, and how to tell that one exists in the caller's tenant. A thread is only as private
/// as the record it hangs off, so reading or joining one needs exactly what reading the record needs.
/// </summary>
public sealed record CommentTarget(
    string EntityType,
    string ReadPermission,
    Func<AppDbContext, string, CancellationToken, Task<bool>> ExistsAsync);

/// <summary>
/// Declares a slice's commentable records (reflection-discovered). Comments on any type no slice declares
/// are refused — so a slice that is stripped from a scaffold takes its threads with it, and a new
/// <c>&lt;Comments&gt;</c> on an undeclared record fails loudly instead of being readable by everyone.
/// </summary>
public interface ICommentTargetProvider
{
    IEnumerable<CommentTarget> Targets { get; }
}

/// <summary>Every declared target, by entity type.</summary>
public sealed class CommentTargetCatalog(IEnumerable<ICommentTargetProvider> providers)
{
    private readonly Dictionary<string, CommentTarget> _targets =
        providers.SelectMany(p => p.Targets).ToDictionary(t => t.EntityType, StringComparer.Ordinal);

    public CommentTarget? Find(string entityType) => _targets.GetValueOrDefault(entityType);
}

/// <summary>Registers the catalog and every <see cref="ICommentTargetProvider"/> in the assembly.</summary>
public sealed class CommentServiceRegistrar : IServiceRegistrar
{
    public void Register(IServiceCollection services)
    {
        foreach (var provider in typeof(ICommentTargetProvider).Assembly.GetTypes()
                     .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ICommentTargetProvider).IsAssignableFrom(t)))
            services.AddSingleton(typeof(ICommentTargetProvider), provider);
        services.AddSingleton<CommentTargetCatalog>();
    }
}
