namespace PayLink.Api.Accounts;

public enum UserRole { Customer, Agent, Admin, Support }
public enum VerificationLevel { Basic, Verified }
public enum AccountStatus { Active, Blocked }

public enum WalletType { Customer, Agent, FeeIncome, BillerPayable, ExternalFunding }

public enum LedgerEntryType { TopUp, Hold, Charge, Release, Refund, Fee, Commission, Reversal }
public enum BalanceBucket { Available, Held }
public enum TopupSourceType { SimulatedCard, AgentCash }
public enum TopupStatus { Success, Declined }
public enum ReviewStatus { Pending, Approved, Rejected }