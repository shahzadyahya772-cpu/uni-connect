using System;
using System.Collections.Generic;
using System.Text;

namespace UniConnect.Infrastructure.Services
{
    public interface IEmailService
    {
        Task SendEmailAsync(string to, string subject, string htmlMessage);

    }
}
