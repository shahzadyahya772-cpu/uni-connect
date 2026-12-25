using MailKit.Net.Smtp;
using MimeKit;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MailKit;



namespace UniConnect.Infrastructure.Services
{
    public class EmailService:IEmailService
    {
        private readonly IConfiguration _configuration;

        public EmailService(IConfiguration configuration)
        {
            _configuration = configuration;
        }
        public async Task SendEmailAsync(string to, string subject, string htmlMessage)
        {
            //Creating the email message
            var email = new MimeMessage();
            // Set the sender's email address and name
            email.From.Add(new MailboxAddress(_configuration["EmailSettings:SenderName"], _configuration["EmailSettings:SenderEmail"]));
            //Set the recipient's email address
            email.To.Add(  MailboxAddress.Parse(to));
            //Set the subject of the email
            email.Subject = subject;
            //Set the body of the email
            email.Body = new BodyBuilder
            {
                HtmlBody = htmlMessage
            }.ToMessageBody();
            //Sending the email using SMTP
            using var smtp = new SmtpClient();
            //Connect to the SMTP server
            await smtp.ConnectAsync(_configuration["EmailSettings:Host"], int.Parse(_configuration["EmailSettings:Port"]), SecureSocketOptions.StartTls);
            //Authenticate with the SMTP server
            await smtp.AuthenticateAsync(_configuration["EmailSettings:SMTPLogin"], _configuration["EmailSettings:SMTPKey"]);
            //Send the email
            await smtp.SendAsync(email);
            //Disconnect from the SMTP server
            await smtp.DisconnectAsync(true);
        }
    }
}
