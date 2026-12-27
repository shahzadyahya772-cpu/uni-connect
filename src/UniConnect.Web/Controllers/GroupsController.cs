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
            .Include(g => g.Memberships)
            .Include(g => g.CreatedByStudent)
            .Include("Subject")
            .AsNoTracking()
            .Where(g => g.Memberships.Any(m => m.StudentId == currentId &&
                (m.Status == MembershipStatus.Accepted || m.Status == MembershipStatus.Invited)))
            .OrderBy(g => g.Name)
            .ToListAsync(cancellationToken);

        var acceptedGroups = groups
            .Where(g => g.Memberships.Any(m => m.StudentId == currentId && m.Status == MembershipStatus.Accepted))
            .ToList();

        var invitedGroups = groups
            .Where(g => g.Memberships.Any(m => m.StudentId == currentId && m.Status == MembershipStatus.Invited))
            .ToList();

        var model = new MyGroupsViewModel
        {
            Groups = acceptedGroups.Select(g =>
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
            }).ToList(),
            PendingInvitations = invitedGroups.Select(g =>
            {
                var accepted = g.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
                var invite = g.Memberships.First(m => m.StudentId == currentId && m.Status == MembershipStatus.Invited);
                return new GroupInvitationViewModel
                {
                    MembershipId = invite.Id,
                    GroupId = g.Id,
                    GroupName = g.Name,
                    GroupKind = g.GroupKind,
                    Tag = g.Tag,
                    OwnerName = g.CreatedByStudent?.FullName ?? "Group owner",
                    Role = string.IsNullOrWhiteSpace(invite.Role) ? "Member" : invite.Role,
                    AcceptedCount = accepted,
                    MaxCapacity = g.MaxCapacity,
                    CapacityUnit = g.CapacityUnit,
                    IsFull = g.IsFull(accepted),
                    InvitedAgo = UiConstants.TimeAgo(invite.RequestedAtUtc),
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
        var sportsGroup = group as SportsGroup;
        var isSports = sportsGroup is not null;

        var acceptedRoles = acceptedMemberships.Select(m => m.Role).ToList();
        var openSlotLabels = sportsGroup is not null
            ? sportsGroup.GetRemainingOpenSlotLabels(acceptedRoles, openSpots)
            : Enumerable.Range(0, openSpots).Select(i => group.GetOpenSlotLabel(i)).ToList();

        var roleRequirements = sportsGroup?.RoleRequirements ?? Array.Empty<RoleRequirement>();
        var roleCounts = acceptedRoles
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .GroupBy(r => r.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        var roleBreakdown = roleRequirements
            .Where(req => !GroupMembershipService.IsReservedLeaderRole(req.RoleName))
            .Select(req => new RoleRequirementProgressViewModel
            {
                RoleName = req.RoleName,
                RequiredCount = req.Count,
                FilledCount = roleCounts.GetValueOrDefault(req.RoleName, 0),
                HasExplicitCount = req.HasExplicitCount
            })
            .ToList();

        var inviteSuggestions = isSports
            ? roleRequirements.Select(r => r.RoleName)
                .Concat(UiConstants.SportsRoles)
                .Where(r => !GroupMembershipService.IsReservedLeaderRole(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
            : new List<string> { "Member", "Note-taker", "Presenter", "Moderator" };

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
            ViewerHasPendingInvite = viewerMembership?.Status == MembershipStatus.Invited,
            ViewerInviteMembershipId = viewerMembership?.Status == MembershipStatus.Invited ? viewerMembership.Id : 0,
            ViewerInvitedRole = viewerMembership?.Status == MembershipStatus.Invited ? viewerMembership.Role : null,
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
            OpenSlots = openSlotLabels
                .Select((label, i) => new RosterSlotViewModel { Index = i, Label = label })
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
            InviteRoleSuggestions = inviteSuggestions,
            RoleBreakdown = roleBreakdown,
            HasExplicitRoleCounts = roleRequirements.Any(r => r.HasExplicitCount),
            TotalRequiredRolesCount = roleRequirements.Any(r => r.HasExplicitCount) ? roleRequirements.Sum(r => r.Count) : 0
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
                    RequestedRole = string.IsNullOrWhiteSpace(m.Role) ? "Member" : m.Role,
                    RequestedAtUtc = m.RequestedAtUtc,
                    RequestedAgo = UiConstants.TimeAgo(m.RequestedAtUtc)
                })
                .ToList();

            model.SentInvitations = group.Memberships
                .Where(m => m.Status == MembershipStatus.Invited)
                .OrderByDescending(m => m.RequestedAtUtc)
                .Select(m => new SentInvitationViewModel
                {
                    MembershipId = m.Id,
                    StudentId = m.StudentId,
                    FullName = m.Student?.FullName ?? "Student",
                    Initials = m.Student?.Initials ?? "?",
                    AvatarTone = UiConstants.Tone(m.StudentId),
                    Role = string.IsNullOrWhiteSpace(m.Role) ? "Member" : m.Role,
                    SentAgo = UiConstants.TimeAgo(m.RequestedAtUtc)
                })
                .ToList();

            var acceptedIds = acceptedMemberships.Select(m => m.StudentId).ToHashSet(StringComparer.Ordinal);
            var students = await _db.Users.AsNoTracking()
                .Where(s => !_db.UserRoles.Any(ur => ur.UserId == s.Id
                    && _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == DbSeeder.AdminRole)))
                .OrderBy(s => s.FullName)
                .Select(s => new { s.Id, s.FullName, s.RegistrationNo, s.Semester })
                .ToListAsync(cancellationToken);

            model.InviteCandidates = students
                .Where(s => !acceptedIds.Contains(s.Id))
                .Select(s =>
                {
                    var membership = group.Memberships.FirstOrDefault(m => m.StudentId == s.Id);
                    var statusNote = membership?.Status switch
                    {
                        MembershipStatus.Pending => "request pending",
                        MembershipStatus.Invited => "invitation pending",
                        MembershipStatus.Rejected => "previously declined",
                        _ => "not in group"
                    };

                    return new InviteCandidateViewModel
                    {
                        StudentId = s.Id,
                        FullName = s.FullName,
                        RegistrationNo = s.RegistrationNo,
                        Semester = s.Semester,
                        StatusNote = statusNote,
                        Disabled = membership?.Status is MembershipStatus.Invited or MembershipStatus.Pending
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

        string formattedNeededRoles = string.Empty;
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

            var (reqs, reqError) = BuildRoleRequirements(model.RoleNames, model.RoleCounts, model.MaxCapacity);
            if (reqError is not null)
            {
                ModelState.AddModelError(nameof(CreateGroupViewModel.NeededRoles), reqError);
            }
            else if (reqs.Count > 0)
            {
                formattedNeededRoles = SportsGroup.FormatRoleRequirements(reqs);
                if (formattedNeededRoles.Length > 250)
                {
                    ModelState.AddModelError(nameof(CreateGroupViewModel.NeededRoles), "Too many custom roles — please shorten the role names or remove a few rows.");
                }
            }
            else if (!string.IsNullOrWhiteSpace(model.NeededRoles))
            {
                var parsed = SportsGroup.ParseRoleRequirements(model.NeededRoles);
                if (parsed.Any(r => r.HasExplicitCount) && parsed.Sum(r => r.Count) > model.MaxCapacity)
                {
                    ModelState.AddModelError(nameof(CreateGroupViewModel.NeededRoles),
                        $"Total required role slots ({parsed.Sum(r => r.Count)}) cannot exceed max capacity ({model.MaxCapacity}).");
                }
                formattedNeededRoles = model.NeededRoles.Trim();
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
                NeededRoles = formattedNeededRoles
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
    public async Task<IActionResult> RequestToJoin(int groupId, string? role, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.RequestToJoinAsync(groupId, currentId, role, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (result.Error == MembershipError.GroupNotFound)
        {
            return RedirectToAction(nameof(Mine));
        }

        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    [HttpPost]
    public async Task<IActionResult> Respond(int membershipId, int groupId, bool accept, string? role, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.RespondToRequestAsync(membershipId, currentId, accept, role, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    [HttpPost]
    public async Task<IActionResult> RespondToInvite(int membershipId, int groupId, bool accept, string? returnUrl, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.RespondToInviteAsync(membershipId, currentId, accept, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(accept && result.Succeeded ? nameof(Details) : nameof(Mine),
            accept && result.Succeeded ? new { id = groupId } : null);
    }

    [HttpPost]
    public async Task<IActionResult> CancelJoinRequest(int groupId, string? returnUrl, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.CancelJoinRequestAsync(groupId, currentId, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    [HttpPost]
    public async Task<IActionResult> CancelInvite(int membershipId, int groupId, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.CancelInviteAsync(membershipId, currentId, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    [HttpPost]
    public async Task<IActionResult> UpdateRoleRequirements(
        int groupId,
        List<string>? roleNames,
        List<int?>? roleCounts,
        CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var group = await _db.SportsGroups.FirstOrDefaultAsync(g => g.Id == groupId, cancellationToken);
        if (group is null)
        {
            TempData["Error"] = "Sports group not found.";
            return RedirectToAction(nameof(Mine));
        }

        if (!string.Equals(group.CreatedByStudentId, currentId, StringComparison.Ordinal))
        {
            TempData["Error"] = "Only the group owner can update role requirements.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        var (reqs, error) = BuildRoleRequirements(roleNames ?? new List<string>(), roleCounts ?? new List<int?>(), group.MaxCapacity);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        var formatted = SportsGroup.FormatRoleRequirements(reqs);
        if (formatted.Length > 250)
        {
            TempData["Error"] = "Too many custom roles — please shorten the role names or remove a few rows.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        group.NeededRoles = formatted;
        await _db.SaveChangesAsync(cancellationToken);

        TempData["Success"] = reqs.Count == 0
            ? "Custom role requirements cleared."
            : "Role requirements updated.";
        return RedirectToAction(nameof(Details), new { id = groupId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var group = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Memberships)
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

        if (group is null)
        {
            return NotFound();
        }

        if (!string.Equals(group.CreatedByStudentId, currentId, StringComparison.Ordinal))
        {
            TempData["Error"] = "Only the group owner can edit this group.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var acceptedCount = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
        var model = new EditGroupViewModel
        {
            Id = group.Id,
            GroupType = group is StudyGroup ? "Study" : "Sports",
            AcceptedCount = acceptedCount,
            Name = group.Name,
            Description = group.Description,
            MaxCapacity = group.MaxCapacity
        };

        if (group is SportsGroup sportsGroup)
        {
            model.SportType = sportsGroup.SportType;
            model.Schedule = sportsGroup.Schedule;
            model.Location = sportsGroup.Location;
            model.NeededRoles = sportsGroup.NeededRoles;
            var reqs = sportsGroup.RoleRequirements;
            model.RoleNames = reqs.Select(r => r.RoleName).ToList();
            model.RoleCounts = reqs.Select(r => (int?)r.Count).ToList();
        }
        else if (group is StudyGroup studyGroup)
        {
            model.SubjectId = studyGroup.SubjectId;
            model.Level = studyGroup.Level;
            model.SubjectOptions = await LoadSubjectOptionsAsync(cancellationToken);
        }

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(EditGroupViewModel model, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var group = await _db.Groups
            .Include(g => g.Memberships)
            .FirstOrDefaultAsync(g => g.Id == model.Id, cancellationToken);

        if (group is null)
        {
            return NotFound();
        }

        if (!string.Equals(group.CreatedByStudentId, currentId, StringComparison.Ordinal))
        {
            TempData["Error"] = "Only the group owner can edit this group.";
            return RedirectToAction(nameof(Details), new { id = model.Id });
        }

        var acceptedCount = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
        model.AcceptedCount = acceptedCount;
        model.GroupType = group is StudyGroup ? "Study" : "Sports";

        if (model.MaxCapacity < acceptedCount)
        {
            ModelState.AddModelError(
                nameof(EditGroupViewModel.MaxCapacity),
                $"Maximum capacity cannot be less than the {acceptedCount} accepted {(group.CapacityUnit)} currently in this group.");
        }

        string formattedNeededRoles = string.Empty;
        if (group is SportsGroup)
        {
            if (string.IsNullOrWhiteSpace(model.SportType))
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.SportType), "Sport is required for a sports group.");
            }

            if (string.IsNullOrWhiteSpace(model.Schedule))
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.Schedule), "Schedule is required for a sports group.");
            }

            if (string.IsNullOrWhiteSpace(model.Location))
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.Location), "Location is required for a sports group.");
            }

            var (reqs, reqError) = BuildRoleRequirements(model.RoleNames, model.RoleCounts, model.MaxCapacity);
            if (reqError is not null)
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.NeededRoles), reqError);
            }
            else if (reqs.Count > 0)
            {
                formattedNeededRoles = SportsGroup.FormatRoleRequirements(reqs);
                if (formattedNeededRoles.Length > 250)
                {
                    ModelState.AddModelError(nameof(EditGroupViewModel.NeededRoles), "Too many custom roles — please shorten the role names or remove a few rows.");
                }
            }
        }
        else if (group is StudyGroup)
        {
            if (model.SubjectId is null)
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.SubjectId), "Choose a subject for the study group.");
            }
            else if (!await _db.StudySubjects.AnyAsync(s => s.Id == model.SubjectId, cancellationToken))
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.SubjectId), "Choose a valid subject from the list.");
            }

            if (string.IsNullOrWhiteSpace(model.Level))
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.Level), "Level is required for a study group.");
            }
            else if (!UiConstants.Levels.Contains(model.Level.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(EditGroupViewModel.Level), "Level must be Beginner, Intermediate or Advanced.");
            }
        }

        if (!ModelState.IsValid)
        {
            if (group is StudyGroup)
            {
                model.SubjectOptions = await LoadSubjectOptionsAsync(cancellationToken);
            }
            return View(model);
        }

        group.Name = model.Name.Trim();
        group.Description = model.Description.Trim();
        group.MaxCapacity = model.MaxCapacity;

        if (group is SportsGroup sg)
        {
            sg.SportType = model.SportType!.Trim();
            sg.Schedule = model.Schedule!.Trim();
            sg.Location = model.Location!.Trim();
            sg.NeededRoles = formattedNeededRoles;
        }
        else if (group is StudyGroup stg)
        {
            stg.SubjectId = model.SubjectId!.Value;
            stg.Level = UiConstants.Levels.First(l => string.Equals(l, model.Level!.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        await _db.SaveChangesAsync(cancellationToken);
        TempData["Success"] = $"“{group.Name}” has been updated.";
        return RedirectToAction(nameof(Details), new { id = group.Id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int groupId, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _membershipService.DeleteGroupAsync(groupId, currentId, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (!result.Succeeded && result.Error == MembershipError.NotGroupOwner)
        {
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        return RedirectToAction(nameof(Mine));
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

    private static (List<RoleRequirement> Requirements, string? Error) BuildRoleRequirements(
        IReadOnlyList<string> roleNames,
        IReadOnlyList<int?> roleCounts,
        int maxCapacity)
    {
        var result = new List<RoleRequirement>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rowCount = Math.Max(roleNames.Count, roleCounts.Count);

        for (var i = 0; i < rowCount; i++)
        {
            var rawName = i < roleNames.Count ? roleNames[i] : string.Empty;
            var name = (rawName ?? string.Empty).Trim();
            var count = i < roleCounts.Count ? roleCounts[i] : null;

            if (name.Length == 0 && (!count.HasValue || count.Value == 0))
            {
                continue;
            }

            if (name.Length == 0)
            {
                return (new List<RoleRequirement>(), "Each role requirement needs a role name (e.g. Bowler or Batsman).");
            }

            if (name.Length > 40)
            {
                return (new List<RoleRequirement>(), $"Role name “{name[..20]}…” cannot exceed 40 characters.");
            }

            if (name.Contains(',') || name.Contains(':'))
            {
                return (new List<RoleRequirement>(), $"Role name “{name}” cannot contain commas or colons.");
            }

            if (GroupMembershipService.IsReservedLeaderRole(name))
            {
                return (new List<RoleRequirement>(), $"“{name}” is reserved for the group creator and cannot be added as a custom role requirement.");
            }

            if (!count.HasValue || count.Value < 1 || count.Value > 30)
            {
                return (new List<RoleRequirement>(), $"Please enter a valid player count (1–30) for “{name}”.");
            }

            if (!seen.Add(name))
            {
                return (new List<RoleRequirement>(), $"Duplicate role “{name}” — combine its count into a single row.");
            }

            result.Add(new RoleRequirement(name, count.Value, HasExplicitCount: true));
        }

        var total = result.Sum(r => r.Count);
        if (total > maxCapacity)
        {
            return (new List<RoleRequirement>(),
                $"Total required role slots ({total}) cannot exceed maximum group capacity ({maxCapacity}).");
        }

        return (result, null);
    }

    private async Task<List<CatalogOption>> LoadSubjectOptionsAsync(CancellationToken cancellationToken) =>
        await _db.StudySubjects.AsNoTracking()
            .OrderBy(s => s.Name).ThenBy(s => s.Level)
            .Select(s => new CatalogOption(s.Id, $"{s.Name} · {s.Level}"))
            .ToListAsync(cancellationToken);
}
