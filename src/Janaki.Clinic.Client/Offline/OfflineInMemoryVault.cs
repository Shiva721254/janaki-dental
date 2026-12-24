using System.Security.Cryptography;

namespace Janaki.Clinic.Client.Offline;

public interface IOfflineDecryptedSessionState
{
    bool IsUnlocked { get; }

    Guid? ActiveAccountId { get; }

    void Unlock(Guid accountId, byte[] decryptedKeyMaterial);

    bool TryUseKeyMaterial<T>(Guid expectedAccountId, Func<ReadOnlySpan<byte>, T> operation, out T? result);

    void ClearAndLock();
}

public sealed class OfflineInMemoryVault : IOfflineDecryptedSessionState, IDisposable
{
    private readonly Lock _gate = new();
    private byte[]? _keyBuffer;

    public bool IsUnlocked { get; private set; }

    public Guid? ActiveAccountId { get; private set; }

    public void Unlock(Guid accountId, byte[] decryptedKeyMaterial)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("Account ID is required.", nameof(accountId));
        if (decryptedKeyMaterial is null || decryptedKeyMaterial.Length == 0)
            throw new ArgumentException("Decrypted key material is required.", nameof(decryptedKeyMaterial));
        lock (_gate)
        {
            ZeroizeBufferLocked();
            _keyBuffer = [.. decryptedKeyMaterial];
            ActiveAccountId = accountId;
            IsUnlocked = true;
        }
    }

    public bool TryUseKeyMaterial<T>(Guid expectedAccountId, Func<ReadOnlySpan<byte>, T> operation, out T? result)
    {
        ArgumentNullException.ThrowIfNull(operation);
        lock (_gate)
        {
            if (!IsUnlocked || ActiveAccountId != expectedAccountId || _keyBuffer is null)
            {
                result = default;
                return false;
            }

            result = operation(_keyBuffer);
            return true;
        }
    }

    public void ClearAndLock()
    {
        lock (_gate)
        {
            ZeroizeBufferLocked();
            ActiveAccountId = null;
            IsUnlocked = false;
        }
    }

    public void Dispose() => ClearAndLock();

    private void ZeroizeBufferLocked()
    {
        if (_keyBuffer is null) return;
        CryptographicOperations.ZeroMemory(_keyBuffer);
        _keyBuffer = null;
    }
}
