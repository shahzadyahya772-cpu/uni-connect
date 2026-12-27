using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using UniConnect.Core.Entities;

namespace UniConnect.Web.Services;

/// <summary>Settings of the password reset link. It expires much sooner than the e-mail confirmation link.</summary>
public class PasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public const int DefaultMinutes = 15;

    public PasswordResetTokenProviderOptions()
    {
        Name = PasswordResetTokenProvider.ProviderName;
        TokenLifespan = TimeSpan.FromMinutes(DefaultMinutes);
    }
}

/// <summary>Creates and checks password reset tokens with their own, short lifetime.</summary>
public class PasswordResetTokenProvider : DataProtectorTokenProvider<Student>
{
    public const string ProviderName = "PasswordReset";

    public PasswordResetTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<PasswordResetTokenProviderOptions> options,
        ILogger<DataProtectorTokenProvider<Student>> logger)
        : base(dataProtectionProvider, options, logger)
    {
    }
}
