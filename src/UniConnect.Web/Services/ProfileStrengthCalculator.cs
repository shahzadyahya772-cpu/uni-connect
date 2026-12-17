using UniConnect.Core.Entities;
using UniConnect.Core.Enums;

namespace UniConnect.Web.Services;

public sealed record ProfileStrengthResult(int Score, string Label, List<string> Tips);

/// <summary>
/// Turns profile completeness into a 0-100 score plus concrete next steps. Shared by
/// the Profile page, the Dashboard sidebar and the "complete your profile" nudge.
/// </summary>
public static class ProfileStrengthCalculator
{
    public static ProfileStrengthResult Calculate(Student student)
    {
        var tips = new List<string>();
        var score = 0;

        if (!string.IsNullOrWhiteSpace(student.Bio))
        {
            score += 15;
        }
        else
        {
            tips.Add("Add a short bio so peers know what you want to collaborate on.");
        }

        if (!string.IsNullOrWhiteSpace(student.ProfilePhotoUrl))
        {
            score += 5;
        }
        else
        {
            tips.Add("Add a profile photo URL (optional) to stand out in match cards.");
        }

        var interestCount = student.Interests.Count;
        if (interestCount >= 3)
        {
            score += 20;
        }
        else
        {
            if (interestCount >= 1)
            {
                score += 10;
            }

            tips.Add(interestCount == 0 ? "Pick at least three interests." : "Add one or two more interests for richer matches.");
        }

        var offeredCount = student.StudentSkills.Count(s => s.Direction == SkillDirection.Offered);
        if (offeredCount >= 2)
        {
            score += 20;
        }
        else
        {
            if (offeredCount == 1)
            {
                score += 10;
            }

            tips.Add(offeredCount == 0 ? "List skills you can teach." : "Offer one more skill you can teach.");
        }

        var wantedCount = student.StudentSkills.Count(s => s.Direction == SkillDirection.Wanted);
        if (wantedCount >= 2)
        {
            score += 15;
        }
        else
        {
            if (wantedCount == 1)
            {
                score += 8;
            }

            tips.Add(wantedCount == 0 ? "List skills you want to learn." : "Add another skill you want to learn.");
        }

        var subjectCount = student.StudySubjects.Count;
        if (subjectCount >= 2)
        {
            score += 15;
        }
        else
        {
            if (subjectCount == 1)
            {
                score += 8;
            }

            tips.Add(subjectCount == 0 ? "Add the subjects you are studying." : "Add one more study subject.");
        }

        var availabilityCount = student.Availabilities.Count;
        if (availabilityCount >= 2)
        {
            score += 10;
        }
        else
        {
            if (availabilityCount == 1)
            {
                score += 5;
            }

            tips.Add(availabilityCount == 0 ? "Mark your free weekly slots." : "Mark one more free slot so groups can find you.");
        }

        score = Math.Clamp(score, 0, 100);
        var label = score switch
        {
            >= 85 => "All-star profile",
            >= 60 => "Strong profile",
            >= 30 => "Getting there",
            _ => "Just starting"
        };

        if (tips.Count == 0)
        {
            tips.Add("Your profile is complete — nice work!");
        }

        return new ProfileStrengthResult(score, label, tips);
    }
}
