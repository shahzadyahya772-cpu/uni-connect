namespace UniConnect.Infrastructure.Services;

public enum MembershipError
{
    None = 0,
    GroupNotFound = 1,
    StudentNotFound = 2,
    AlreadyMember = 3,
    RequestAlreadyPending = 4,
    GroupFull = 5,
    RequestNotFound = 6,
    NotGroupOwner = 7,
    RequestAlreadyReviewed = 8,
    AlreadyInvited = 9,
    NotInvitedStudent = 10,
    ReservedRole = 11,
    RoleFull = 12
}

/// <summary>Outcome of a group membership operation, with a UI-safe message.</summary>
public sealed record MembershipResult(
    bool Succeeded,
    MembershipError Error,
    string Message,
    int MembershipId = 0)
{
    public static MembershipResult Success(string message, int membershipId = 0) =>
        new(true, MembershipError.None, message, membershipId);

    public static MembershipResult Failure(MembershipError error, string message) =>
        new(false, error, message);
}
