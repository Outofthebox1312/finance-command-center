namespace FinanceCommandCenter.Core.Security;

/// <summary>The password did not unlock the vault (or the vault file was altered).</summary>
public sealed class IncorrectPasswordException() : Exception("The password is incorrect.");

/// <summary>The key does not decrypt the database file (wrong key file, or the file is not a database).</summary>
public sealed class WrongDatabaseKeyException(Exception inner)
    : Exception("The database could not be decrypted with this key.", inner);
