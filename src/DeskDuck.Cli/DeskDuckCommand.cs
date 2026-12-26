using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.DependencyInjection;
using DeskDuck.Infrastructure.LocalCommands;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskDuck.Cli;

/// <summary>Defines the commands.</summary>
internal static class DeskDuckCommand
{
    private const string DefaultSource = "CommandLine";

    /// <summary>Creates the command with all its subcommands.</summary>
    /// <param name="paths">The files used by the application.</param>
    public static RootCommand Create(AppPaths paths) => new(
        "Sends notifications to DeskDuck and controls it. Exit codes: 0 = done, 1 = wrong call, 2 = not delivered.")
    {
        CreateNotify(paths),
        CreateOpen(paths),
        CreateDoNotDisturb(paths),
        CreateRequest(
            new Command("show", "Brings the character back to the main monitor."),
            paths,
            _ => new BringBackRequest()),
        CreateRequest(new Command("exit", "Ends DeskDuck."), paths, _ => new ExitRequest()),
    };

    private static Command CreateNotify(AppPaths paths)
    {
        Argument<string> text = new("text") { Description = "The text of the notification." };
        text.Validators.Add(result =>
        {
            if (string.IsNullOrWhiteSpace(result.GetValue(text)))
                result.AddError("The text must not be empty.");
        });

        Option<string?> title = new("--title", "-t") { Description = "The title. Default: the source." };
        Option<string> source = new("--source")
        {
            Description = "The sender. The app can have a separate rule for each sender.",
            DefaultValueFactory = _ => DefaultSource,
        };
        Option<NotificationSeverity> severity = new("--severity", "-s")
        {
            Description = "How important the notification is.",
            DefaultValueFactory = _ => NotificationSeverity.Info,
            CustomParser = ParseName<NotificationSeverity>,
        };
        Option<string?> link = new("--link", "-l")
        {
            Description = "A web address that belongs to the notification.",
        };
        link.Validators.Add(result =>
        {
            if (result.GetValue(link) is { } value && !WebAddress.TryParse(value, out _))
                result.AddError("The link must be a web address that starts with http:// or https://.");
        });

        Option<bool> useRabbitMq = new("--rabbitmq")
        {
            Description = "Sends the notification with RabbitMQ, for example to another computer.",
        };

        Command command = new("notify", "Shows a notification.")
        {
            text, title, source, severity, link, useRabbitMq,
        };
        command.SetAction((result, cancellationToken) =>
        {
            NotificationMessage message = new()
            {
                Source = result.GetValue(source),
                Severity = result.GetValue(severity),
                Title = result.GetValue(title),
                Text = result.GetValue(text),
                Link = result.GetValue(link),
            };

            TextWriter error = result.InvocationConfiguration.Error;
            return result.GetValue(useRabbitMq)
                ? PublishAsync(paths, message, error, cancellationToken)
                : SendAsync(paths, new NotifyRequest(message), error, cancellationToken);
        });

        return command;
    }

    private static Command CreateOpen(AppPaths paths)
    {
        Argument<WindowKind> window = new("window")
        {
            Description = "The window.",
            CustomParser = ParseName<WindowKind>,
        };
        return CreateRequest(
            new Command("open", "Opens a window.") { window },
            paths,
            result => new OpenWindowRequest(result.GetValue(window)));
    }

    private static Command CreateDoNotDisturb(AppPaths paths)
    {
        Option<int?> minutes = new("--minutes", "-m")
        {
            Description = "How long it stays on. Default: until you turn it off.",
            CustomParser = ParseMinutes,
        };

        return new Command("dnd", "Turns \"do not disturb\" on or off.")
        {
            CreateRequest(
                new Command("on", "Holds back notifications.") { minutes },
                paths,
                result => new DoNotDisturbRequest(IsOn: true, result.GetValue(minutes))),
            CreateRequest(
                new Command("off", "Shows notifications again."),
                paths,
                _ => new DoNotDisturbRequest(IsOn: false)),
        };
    }

    /// <summary>
    /// Only accepts names. The usual parser also accepts numbers, even if there is no value for them.
    /// </summary>
    private static T ParseName<T>(ArgumentResult result)
        where T : struct, Enum
    {
        string text = result.Tokens[0].Value;
        if (Enum.GetNames<T>().Contains(text, StringComparer.OrdinalIgnoreCase))
            return Enum.Parse<T>(text, ignoreCase: true);

        result.AddError($"'{text}' is not valid. Use one of these: {string.Join(", ", Enum.GetNames<T>())}.");
        return default;
    }

    private static int? ParseMinutes(ArgumentResult result)
    {
        if (int.TryParse(result.Tokens[0].Value, CultureInfo.InvariantCulture, out int minutes)
            && minutes is >= 1 and <= DoNotDisturbViewModel.MaxMinutes)
        {
            return minutes;
        }

        result.AddError($"The minutes must be a number between 1 and {DoNotDisturbViewModel.MaxMinutes}.");
        return null;
    }

    /// <summary>Lets a command send a request to the running app.</summary>
    private static Command CreateRequest(
        Command command,
        AppPaths paths,
        Func<ParseResult, LocalRequest> createRequest)
    {
        command.SetAction((result, cancellationToken) => SendAsync(
            paths, createRequest(result), result.InvocationConfiguration.Error, cancellationToken));
        return command;
    }

    private static async Task<int> SendAsync(
        AppPaths paths,
        LocalRequest request,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        LocalResponse response = await new LocalCommandClient(paths).SendAsync(request, cancellationToken);
        if (response.Error is null)
            return ExitCode.Success;

        await error.WriteLineAsync(response.Error, cancellationToken);
        return ExitCode.NotDelivered;
    }

    /// <summary>Sends a notification with RabbitMQ. It uses the settings of the app.</summary>
    private static async Task<int> PublishAsync(
        AppPaths paths,
        NotificationMessage message,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        try
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddDeskDuckConfiguration(paths, typeof(DeskDuckCommand).Assembly)
                .Build();

            using ErrorLogger logger = new(error);
            await using ServiceProvider services = new ServiceCollection()
                .AddLogging(builder => builder.AddProvider(logger))
                .AddDeskDuckPublisher(configuration)
                .BuildServiceProvider();

            // The publisher reports its own errors.
            INotificationPublisher publisher = services.GetRequiredService<INotificationPublisher>();
            return await publisher.PublishAsync(message, cancellationToken)
                ? ExitCode.Success
                : ExitCode.NotDelivered;
        }
        catch (OptionsValidationException ex)
        {
            await error.WriteLineAsync($"The settings are not valid: {ex.Message}", cancellationToken);
            return ExitCode.NotDelivered;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            await error.WriteLineAsync($"{ex.Message} {ex.GetBaseException().Message}", cancellationToken);
            return ExitCode.NotDelivered;
        }
    }
}
