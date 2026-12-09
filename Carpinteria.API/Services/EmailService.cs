using MailKit.Net.Smtp;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace TP5_Servicios_API_REST.Services
{
    public class EmailService
    {
        private readonly IConfiguration _configuration;

        public EmailService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task EnviarCorreoOtpAsync(string destinatarioEmail, string codigoOtp)
        {
            const string asunto = "Código de recuperación de contraseña";
            string cuerpoHtml =
                $"<div style='font-family: Arial, sans-serif; padding: 20px;'>" +
                $"<h2>Recuperación de Contraseña</h2>" +
                $"<p>Has solicitado restablecer tu contraseña. Tu código de verificación de 6 dígitos es:</p>" +
                $"<h1 style='color: #181c24; letter-spacing: 4px;'>{codigoOtp}</h1>" +
                $"<p>Este código expirará en 10 minutos.</p>" +
                $"</div>";

            await EnviarHtmlAsync(destinatarioEmail, asunto, cuerpoHtml);
        }

        public async Task EnviarCorreoVerificacionEmailAsync(string destinatarioEmail, string codigoOtp)
        {
            const string asunto = "Verificación de correo electrónico";
            string cuerpoHtml =
                $"<div style='font-family: Arial, sans-serif; padding: 20px;'>" +
                $"<h2>Verificación de Correo Electrónico</h2>" +
                $"<p>Se solicitó verificar o actualizar este correo electrónico en el sistema. Tu código de verificación de 6 dígitos es:</p>" +
                $"<h1 style='color: #181c24; letter-spacing: 4px;'>{codigoOtp}</h1>" +
                $"<p>Este código expirará en 10 minutos.</p>" +
                $"</div>";

            await EnviarHtmlAsync(destinatarioEmail, asunto, cuerpoHtml);
        }

        private async Task EnviarHtmlAsync(string destinatarioEmail, string asunto, string cuerpoHtml)
        {
            var emailSettings = _configuration.GetSection("EmailSettings");
            string server = emailSettings["Server"] ?? throw new InvalidOperationException("Falta EmailSettings:Server.");
            int port = int.Parse(emailSettings["Port"] ?? throw new InvalidOperationException("Falta EmailSettings:Port."));
            string senderName = emailSettings["SenderName"] ?? "Equipo de Soporte";
            string senderEmail = emailSettings["SenderEmail"] ?? throw new InvalidOperationException("Falta EmailSettings:SenderEmail.");
            string password = emailSettings["Password"] ?? throw new InvalidOperationException("Falta EmailSettings:Password.");

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress(string.Empty, destinatarioEmail));
            message.Subject = asunto;
            message.Body = new TextPart("html") { Text = cuerpoHtml };

            using var client = new SmtpClient();
            try
            {
                await client.ConnectAsync(server, port, MailKit.Security.SecureSocketOptions.StartTls);
                await client.AuthenticateAsync(senderEmail, password);
                await client.SendAsync(message);
            }
            finally
            {
                await client.DisconnectAsync(true);
            }
        }
    }
}