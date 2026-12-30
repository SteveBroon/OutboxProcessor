namespace OutboxProcessor.Security;

public interface IConnectionStringDecryptor
{
    string Decrypt(string encryptedConnectionString);
}
