namespace Editor.Core.Documents;

public interface IDraftStore
{
    Task<IReadOnlyList<DraftRecord>> LoadAllAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(DraftRecord draft, CancellationToken cancellationToken = default);

    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}
