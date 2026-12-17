namespace UniConnect.Core.Interfaces;

/// <summary>
/// Contract for anything that can receive a join request. It lets membership logic
/// depend on capacity rules rather than on the concrete group subtype.
/// </summary>
public interface IJoinable
{
    int Id { get; }
    string Name { get; }
    int MaxCapacity { get; }

    bool IsFull(int acceptedCount);
    bool CanAccept(int acceptedCount);
    int RemainingCapacity(int acceptedCount);
}
