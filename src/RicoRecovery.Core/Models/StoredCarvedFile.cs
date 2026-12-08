namespace RicoRecovery.Core.Models;

public sealed record StoredCarvedFile(
    long Offset,
    long Length,
    string SignatureName,
    string Extension,
    IntegrityStatus Integrity,
    string? Note)
{
    public static StoredCarvedFile From(CarvedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return new StoredCarvedFile(file.Offset, file.Length, file.Signature.Name, file.Extension, file.Integrity, file.Note);
    }

    public CarvedFile? ToCarvedFile(IReadOnlyList<FileSignature> signatures)
    {
        ArgumentNullException.ThrowIfNull(signatures);

        var signature = signatures.FirstOrDefault(candidate => candidate.Name == SignatureName);

        return signature is null ? null : new CarvedFile(Offset, Length, signature, Extension, Integrity, Note);
    }
}
