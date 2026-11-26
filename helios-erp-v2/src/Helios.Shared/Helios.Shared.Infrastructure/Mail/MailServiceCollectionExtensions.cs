using Helios.Shared.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Infrastructure.Mail;

/// <summary>Registrierung des Mailversands (Vorarbeit V-08).</summary>
public static class MailServiceCollectionExtensions
{
    /// <summary>
    /// Liest den Abschnitt <see cref="MailOptions.SectionName"/> und trägt <see cref="IMailSender"/>
    /// ein: mit eingetragenem Mailserver <see cref="SmtpMailSender"/>, sonst
    /// <see cref="RecordingMailSender"/>, das nur festhält. Beide als Singleton.
    /// </summary>
    /// <param name="services">Die Service-Collection des Hosts.</param>
    /// <param name="configuration">Konfiguration des Hosts; das Passwort liest der Versand erst beim Senden daraus.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    /// <exception cref="InvalidOperationException">Die Einstellungen sind unzulässig (<see cref="MailOptions.FromConfiguration"/>).</exception>
    public static IServiceCollection AddHeliosMail(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = MailOptions.FromConfiguration(configuration);
        services.Replace(ServiceDescriptor.Singleton(options));

        if (options.HasServer)
        {
            services.Replace(ServiceDescriptor.Singleton<IMailSender>(provider => new SmtpMailSender(
                options,
                () => configuration[MailOptions.PasswordKey],
                provider.GetRequiredService<ILogger<SmtpMailSender>>())));
        }
        else
        {
            services.TryAddSingleton<RecordingMailSender>();
            services.Replace(ServiceDescriptor.Singleton<IMailSender>(provider => provider.GetRequiredService<RecordingMailSender>()));
        }

        return services;
    }
}
