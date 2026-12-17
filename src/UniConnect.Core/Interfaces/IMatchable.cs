namespace UniConnect.Core.Interfaces;

/// <summary>
/// Common identity surface for anything the matching engine can rank. Students and
/// groups both implement it so match suggestions can point at either target.
/// </summary>
public interface IMatchable
{
    string MatchKey { get; }
    string MatchDisplayName { get; }
}
