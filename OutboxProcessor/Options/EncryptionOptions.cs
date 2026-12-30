namespace OutboxProcessor.Options;

public sealed class EncryptionOptions
{
    public const string SectionName = "Encryption";

    // Base64-encoded 256-bit AES key.
    public string Key { get; set; } = "";
}
