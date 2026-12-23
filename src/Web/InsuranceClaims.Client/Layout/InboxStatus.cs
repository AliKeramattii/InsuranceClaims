namespace InsuranceClaims.Client.Layout;

/// <summary>Whether this session can open the inbox and, if the server said so, how much is unread.</summary>
public readonly record struct InboxStatus(bool Visible, int? Unread);
