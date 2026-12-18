using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Identity;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Identity;

/// <summary>
/// The password rules: at least 13 characters with an upper-case letter, a lower-case letter, a digit and a
/// symbol, and not one of the user's most recent passwords.
/// </summary>
public sealed class PasswordPolicy(
    AppDbContext context,
    IPasswordHasher<AppUser> passwordHasher,
    ISystemSettings settings)
{
    public const int MinimumLength = 13;

    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%*?-_";

    /// <summary>One error per unmet rule, so the client can show exactly what is missing.</summary>
    public static List<Error> ValidateComplexity(string password)
    {
        var errors = new List<Error>();

        if (password.Length < MinimumLength)
        {
            errors.Add(Error.Validation("Password_Too_Short", $"The password must be at least {MinimumLength} characters long."));
        }

        if (!password.Any(char.IsAsciiLetterUpper))
        {
            errors.Add(Error.Validation("Password_Requires_Upper", "The password must contain an upper-case letter (A-Z)."));
        }

        if (!password.Any(char.IsAsciiLetterLower))
        {
            errors.Add(Error.Validation("Password_Requires_Lower", "The password must contain a lower-case letter (a-z)."));
        }

        if (!password.Any(char.IsAsciiDigit))
        {
            errors.Add(Error.Validation("Password_Requires_Digit", "The password must contain a digit (0-9)."));
        }

        if (password.All(char.IsLetterOrDigit))
        {
            errors.Add(Error.Validation("Password_Requires_Symbol", "The password must contain a special character such as ! @ # $ %."));
        }

        return errors;
    }

    public async Task<List<Error>> ValidateAsync(AppUser user, string newPassword, CancellationToken ct = default)
    {
        var errors = ValidateComplexity(newPassword);
        if (errors.Count > 0)
        {
            return errors;
        }

        var historyCount = (await settings.GetAsync(ct)).PasswordHistoryCount;

        var previousHashes = await context.PasswordHistory
            .Where(entry => entry.UserId == user.Id)
            .OrderByDescending(entry => entry.CreatedUtc)
            .Select(entry => entry.PasswordHash)
            .Take(historyCount)
            .ToListAsync(ct);

        // The current password is always refused, whatever the history setting.
        if (user.PasswordHash is not null)
        {
            previousHashes.Add(user.PasswordHash);
        }

        if (previousHashes.Any(hash => passwordHasher.VerifyHashedPassword(user, hash, newPassword) != PasswordVerificationResult.Failed))
        {
            errors.Add(Error.Validation("Password_Reused", "This password was used recently. Choose one you have not used before."));
        }

        return errors;
    }

    /// <summary>Queues the user's current hash into the history; stored by the caller's next save.</summary>
    public void Record(AppUser user)
    {
        if (user.PasswordHash is null)
        {
            return;
        }

        context.PasswordHistory.Add(new PasswordHistory
        {
            UserId = user.Id,
            PasswordHash = user.PasswordHash,
            CreatedUtc = DateTime.UtcNow
        });
    }

    /// <summary>A random 16-character password that satisfies the policy, without look-alike characters.</summary>
    public static string GenerateTemporary()
    {
        const int length = 16;
        var all = Upper + Lower + Digits + Symbols;
        var characters = new List<char>
        {
            Pick(Upper), Pick(Lower), Pick(Digits), Pick(Symbols)
        };

        while (characters.Count < length)
        {
            characters.Add(Pick(all));
        }

        var shuffled = characters.ToArray();
        RandomNumberGenerator.Shuffle<char>(shuffled);
        return new string(shuffled);

        static char Pick(string source) => source[RandomNumberGenerator.GetInt32(source.Length)];
    }
}
