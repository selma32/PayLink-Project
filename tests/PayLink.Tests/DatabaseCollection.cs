namespace PayLink.Tests;

// Test classes in the same collection run one after another, so they don't rebuild the database at the same time.
[CollectionDefinition("Database")]
public class DatabaseCollection { }