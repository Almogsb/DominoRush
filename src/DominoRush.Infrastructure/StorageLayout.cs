namespace DominoRush.Infrastructure;
public enum PlayerStoreKind
{
    File,
    Sqlite,
    Postgres,
}

/// <summary>
/// Where a store keeps its player state and audit files. The file repository is one implementation; a
/// database adapter can still expose a virtual state path beside its data root so the audit ledger keeps
/// the same on-disk contract.
/// </summary>
public interface IStorageLayout
{
    string DataDirectory { get; }

    string StatePath(string playerId);
}

