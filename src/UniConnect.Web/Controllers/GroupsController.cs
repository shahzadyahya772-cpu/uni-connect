using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;
using UniConnect.Web.Helpers;
using UniConnect.Web.Services;
using UniConnect.Web.ViewModels;
using UniConnect.Web.ViewModels.Browse;
using UniConnect.Web.ViewModels.Groups;

namespace UniConnect.Web.Controllers;

[Authorize]
public class GroupsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly GroupMembershipService _membershipService;
    private readonly UserManager<Student> _userManager;

    public GroupsController(
        ApplicationDbContext db,
        GroupMembershipService membershipService,
        UserManager<Student> userManager)
    {
        _db = db;
        _membershipService = membershipService;
        _userManager = userManager;
    }

    [HttpGet]
    public IActionResult Index()
    {
        return RedirectToAction("Index", "Browse", new { tab = BrowseTabs.SportsGroups });
    }

    [HttpGet]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var groups = await _db.Groups
            .AsSplitQuery()
            .Include(g => g.Memberships)
            .Include("Subject")
            .AsNoTracking()
            .Where(g => g.Memberships.Any(m => m.StudentId == currentId && m.Status == MembershipStatus.Accepted))
            .OrderBy(g => g.Name)
            .ToListAsync(cancellationToken);

        var model = new MyGroupsViewModel
        {
            Groups = groups.Select(g =>
            {
                var accepted = g.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
                var myMembership = g.Memberships.First(m => m.StudentId == currentId && m.Status == MembershipStatus.Accepted);
                var isOwner = g.CreatedByStudentId == currentId;

                return new MyGroupItemViewModel
                {
                    GroupId = g.Id,
                    Name = g.Name,
                    GroupKind = g.GroupKind,
                    Tag = g.Tag,
                    Role = myMembership.Role,
                    IsOwner = isOwner,
                    IsSportsGroup = g is SportsGroup,
                    AcceptedCount = accepted,
                    MaxCapacity = g.MaxCapacity,
                    CapacityUnit = g.CapacityUnit,
                    CapacityPercent = UiConstants.CapacityPercent(accepted, g.MaxCapacity),
                    CapacityTone = UiConstants.CapacityTone(accepted, g.MaxCapacity),
                    IsFull = g.IsFull(accepted),
                    ScheduleSummary = g.ScheduleSummary,
                    LocationSummary = g.LocationSummary,
                    PendingRequestCount = isOwner ? g.Memberships.Count(m => m.Status == MembershipStatus.Pending) : 0,
                    Initials = UiConstants.Initials(g.Name),
                    AvatarTone = UiConstants.Tone(g.MatchKey)
                };
            }).ToList()
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var group = await _db.Groups
            .AsSplitQuery()
            .Include(g => g.Memberships).ThenInclude(m => m.Student)
            .Include(g => g.CreatedByStudent)
            .Include("Subject")
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

        if (group is null)
        {
            return NotFound();
        }

        var acceptedMemberships = group.Memberships
            .Where(m => m.Status == MembershipStatus.Accepted)
            .OrderByDescending(m => m.Role is "Captain" or "Group Leader")
            .ThenBy(m => m.RequestedAtUtc)
            .ToList();

        var acceptedCount = acceptedMemberships.Count;
        var openSpots = group.RemainingCapacity(acceptedCount);
        var isOwner = group.CreatedByStudentId == currentId;
        var viewerMembership = group.Memberships.FirstOrDefault(m => m.StudentId == currentId);
        var isSports = group is SportsGroup;

        var model = new GroupDetailViewModel
        {
            Id = group.Id,
            Name = group.Name,
            Description = group.Description,
            GroupKind = group.GroupKind,
            Tag = group.Tag,
            ScheduleSummary = group.ScheduleSummary,
            LocationSummary = group.LocationSummary,
            CapacityUnit = group.CapacityUnit,
            IsSportsGroup = isSports,
            AcceptedCount = acceptedCount,
            MaxCapacity = group.MaxCapacity,
            OpenSpots = openSpots,
            CapacityPercent = UiConstants.CapacityPercent(acceptedCount, group.MaxCapacity),
            IsFull = group.IsFull(acceptedCount),
            CapacityTone = UiConstants.CapacityTone(acceptedCount, group.MaxCapacity),
            CapacityText = $"{acceptedCount} / {group.MaxCapacity} {group.CapacityUnit}",
            OwnerName = group.CreatedByStudent?.FullName ?? "Group owner",
            OwnerInitials = group.CreatedByStudent?.Initials ?? "?",
            OwnerTone = UiConstants.Tone(group.CreatedByStudentId),
            ViewerIsOwner = isOwner,
            ViewerIsMember = viewerMembership?.Status == MembershipStatus.Accepted,
            ViewerHasPendingRequest = viewerMembership?.Status == MembershipStatus.Pending,
            ViewerRole = viewerMembership?.Status == MembershipStatus.Accepted ? viewerMembership.Role : null,
            Members = acceptedMemberships.Select(m => new RosterMemberViewModel
            {
                StudentId = m.StudentId,
                FullName = m.Student?.FullName ?? "Student",
                Initials = m.Student?.Initials ?? "?",
                AvatarTone = UiConstants.Tone(m.StudentId),
                Role = m.Role,
                Semester = m.Student?.Semester ?? 0,
                RegistrationNo = m.Student?.RegistrationNo ?? string.Empty,
                IsOwner = m.StudentId == group.CreatedByStudentId,
                IsCurrentUser = m.StudentId == currentId
            }).ToList(),
            OpenSlots = Enumerable.Range(0, openSpots)
                .Select(i => new RosterSlotViewModel { Index = i, Label = group.GetOpenSlotLabel(i) })
                .ToList(),
            NextEventTitle = isSports ? "Next scheduled match" : "Next study session",
            NextEventValue = group.ScheduleSummary,
            NextEventDetail = isSports
                ? $"{group.LocationSummary}. Arrive 15 minutes early for warm-up."
                : $"{group.LocationSummary}. Bring your notes and one tricky question.",
            CapacityRuleNote = isSports
                ? $"UniConnect enforces the {group.MaxCapacity}-player limit for this group. Join requests are blocked as soon as {group.MaxCapacity} players are accepted — currently {acceptedCount}/{group.MaxCapacity} filled."
                : $"UniConnect enforces the {group.MaxCapacity}-member limit for this circle. Join requests are blocked as soon as {group.MaxCapacity} members are accepted — currently {acceptedCount}/{group.MaxCapacity} filled.",
            InviteRoleDefault = "Member",
            InviteRoleSuggestions = isSports
                ? UiConstants.SportsRoles.ToList()
                : new List<string> { "Member", "Note-taker", "Presenter", "Group Leader" }
        };

        if (isOwner)
        {
            model.PendingRequests = group.Memberships
                .Where(m => m.Status == MembershipStatus.Pending)
                .OrderBy(m => m.RequestedAtUtc)
                .Select(m => new PendingRequestViewModel
                {
                    MembershipId = m.Id,
                    StudentId = m.StudentId,
                    FullName = m.Student?.FullName ?? "Student",
                    Initials = m.Student?.Initials ?? "?",
                    AvatarTone = UiConstants.Tone(m.StudentId),
                    RegistrationNo = m.Student?.RegistrationNo ?? string.Empty,
                    Semester = m.Student?.Semester ?? 0,
                    RequestedAtUtc = m.RequestedAtUtc,
                    RequestedAgo = UiConstants.TimeAgo(m.RequestedAtUtc)
                })
                .ToList();

            var acceptedIds = acceptedMemberships.Select(m => m.StudentId).ToHashSet(StringComparer.Ordinal);
            var students = await _db.Users.AsNoTracking()
                .Where(s => !_db.UserRoles.Any(ur => ur.UserId == s.Id
                    && _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == DbSeeder.AdminRole)))
                .OrderBy(s => s.FullName)
                .ToListAsync(cancellationToken);

            model.InviteCandidates = students
                .Where(s => !acceptedIds.Contains(s.Id))
                .Select(s =>
                {
                    var membership = group.Memberships.FirstOrDefault(m => m.StudentId == s.Id);
                    var statusNote = membership?.Status switch
                    {
                        MembershipStatus.Pending => "request pending",
                        MembershipStatus.Rejected => "previously declined",
                        _ => "not in group"
                    };

                    return new InviteCandidateViewModel
                    {
                        StudentId = s.Id,
                        FullName = s.FullName,
                        RegistrationNo = s.RegistrationNo,
                        Semester = s.Semester,
                        StatusNote = statusNote
                    };
                })
                .ToList();
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var model = new CreateGroupViewModel
        {
            SubjectOptions = await LoadSubjectOptionsAsync(cancellationToken)
        };
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateGroupViewModel model, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        model.GroupType = string.Equals(model.GroupType, "Study", StringComparison.OrdinalIgnoreCase) ? "Study" : "Sports";

        if (model.GroupType == "Sports")
        {
            if (string.IsNullOrWhiteSpace(model.SportType))
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.SportType), "Sport is required for a sports group.");
            }

            if (string.IsNullOrWhiteSpace(model.Schedule))
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.Schedule), "Schedule is required for a sports group.");
            }

            if (string.IsNullOrWhiteSpace(model.Location))
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.Location), "Location is required for a sports group.");
            }
        }
        else
        {
            if (model.SubjectId is null)
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.SubjectId), "Choose a subject for the study group.");
            }
            else if (!await _db.StudySubjects.AnyAsync(s => s.Id == model.SubjectId, cancellationToken))
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.SubjectId), "Choose a valid subject from the list.");
            }

            if (string.IsNullOrWhiteSpace(model.Level))
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.Level), "Level is required for a study group.");
            }
            else if (!UiConstants.Levels.Contains(model.Level.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.Level), "Level must be Beginner, Intermediate or Advanced.");
            }
        }

        if (!ModelState.IsValid)
        {
            model.SubjectOptions = await LoadSubjectOptionsAsync(cancellationToken);
            return View(model);
        }

        var now = DateTime.UtcNow;
        Group group;
        string ownerRole;

        if (model.GroupType == "Sports")
        {
            ownerRole = "Captain";
            group = new SportsGroup
            {
                Name = model.Name.Trim(),
                Description = model.Description.Trim(),
                CreatedByStudentId = currentId,
                MaxCapacity = model.MaxCapacity,
                SportType = model.SportType!.Trim(),
                Schedule = model.Schedule!.Trim(),
                Location = model.Location!.Trim(),
                NeededRoles = string.IsNullOrWhiteSpace(model.NeededRoles) ? string.Empty : model.NeededRoles.Trim()
            };
        }
        else
        {
            ownerRole = "Group Leader";
            var level = UiConstants.Levels.First(l => string.Equals(l, model.Level!.Trim(), StringComparison.OrdinalIgnoreCase));
            group = new StudyGroup
            {
                Name = model.Name.Trim(),
                Description = model.Description.Trim(),
                CreatedByStudentId = currentId,
                MaxCapacity = model.MaxCapacity,
                SubjectId = model.SubjectId!.Value,
                Level = level
            };
        }

        // The owner is automatically an accepted member; one SaveChanges keeps both writes atomic.
        group.Memberships.Add(new GroupMembership
        {
            StudentId = currentId,
            Role = ownerRole,
            Status = MembershipStatus.Accepted,
            RequestedAtUtc = now,
            RespondedAtUtc = now
        });

        _db.Groups.Add(group);
        await _db.SaveChangesAsync(cancellationToken);

        TempData["Success"] = $"“{group.Name}” was created. You're the {(model.GroupType == "Sports" ? "captain" : "group leader")}.";
        return RedirectToAction(nameof(Details), new { id = group.Id });
    }

    [HttpPost]
    public async Task<IActionResult> RequestToJoin(int groupId, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.RequestToJoinAsync(groupId, currentId, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (result.Error == MembershipError.GroupNotFound)
        {
            return RedirectToAction(nameof(Mine));
        }

        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    [HttpPost]
    public async Task<IActionResult> Respond(int membershipId, int groupId, bool accept, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.RespondToRequestAsync(membershipId, currentId, accept, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    [HttpPost]
    public async Task<IActionResult> Invite(int groupId, string studentId, string? role, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        if (string.IsNullOrWhiteSpace(studentId))
        {
            TempData["Error"] = "Choose a student to invite.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        var result = await _membershipService.InviteStudentAsync(groupId, currentId, studentId, role, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    private async Task<List<CatalogOption>> LoadSubjectOptionsAsync(CancellationToken cancellationToken) =>
        await _db.StudySubjects.AsNoTracking()
            .OrderBy(s => s.Name).ThenBy(s => s.Level)
            .Select(s => new CatalogOption(s.Id, $"{s.Name} · {s.Level}"))
            .ToListAsync(cancellationToken);
}
