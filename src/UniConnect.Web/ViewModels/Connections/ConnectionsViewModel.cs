using UniConnect.Core.Enums;

namespace UniConnect.Web.ViewModels.Connections;

public class ConnectionsViewModel
{
    public List<ConnectionCardViewModel> Incoming { get; set; } = new();
    public List<ConnectionCardViewModel> Outgoing { get; set; } = new();
    public List<ConnectionCardViewModel> Accepted { get; set; } = new();
    public List<ConnectionCardViewModel> Declined { get; set; } = new();

    public int PendingTotal => Incoming.Count + Outgoing.Count;
    public int AcceptedTotal => Accepted.Count;
}

public class ConnectionCardViewModel
{
    public int RequestId { get; set; }
    public string OtherStudentId { get; set; } = string.Empty;
    public string OtherName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
    public ConnectionType Type { get; set; }
    public string TypeLabel { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public string CreatedAgo { get; set; } = string.Empty;
    public string? RespondedAgo { get; set; }
    public string? ContactEmail { get; set; }
    public bool IsIncoming { get; set; }
    public bool IsOutgoing { get; set; }
    public bool CanRespond { get; set; }
}
