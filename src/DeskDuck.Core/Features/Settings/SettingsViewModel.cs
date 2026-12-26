using System.ComponentModel.DataAnnotations;
using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.Characters;
using DeskDuck.Core.Features.Settings.Sections;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.Settings;

/// <summary>View model of the settings window. Each section takes care of its own values.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsRepository _repository;
    private readonly IAutostart _autostart;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly SettingsSection[] _sections;
    private bool _isLoaded;
    private bool _isAutostartKnown;

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsViewModel"/> class and loads the settings.
    /// </summary>
    /// <param name="repository">Loads and saves the settings.</param>
    /// <param name="catalog">Finds the available characters.</param>
    /// <param name="autostart">Controls the automatic start.</param>
    /// <param name="logger">The logger.</param>
    public SettingsViewModel(
        ISettingsRepository repository,
        ICharacterCatalog catalog,
        IAutostart autostart,
        ILogger<SettingsViewModel> logger)
    {
        _repository = repository;
        _autostart = autostart;
        _logger = logger;

        Character = new CharacterSection(catalog);
        _sections = [General, Character, Notifications, Publishers, Broker, Hotkeys];
        Load();
    }

    /// <summary>Gets language, automatic start, coordinates and chat.</summary>
    public GeneralSection General { get; } = new();

    /// <summary>Gets the character and its movement.</summary>
    public CharacterSection Character { get; }

    /// <summary>Gets display time, sender rules and the automatic "do not disturb".</summary>
    public NotificationSection Notifications { get; } = new();

    /// <summary>Gets system warnings and weather.</summary>
    public PublisherSection Publishers { get; } = new();

    /// <summary>Gets the connection for notifications from other programs.</summary>
    public BrokerSection Broker { get; } = new();

    /// <summary>Gets the hotkeys.</summary>
    public HotkeySection Hotkeys { get; } = new();

    /// <summary>Gets or sets the error to show, or <c>null</c> when everything is fine.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    /// <summary>Gets a value indicating whether there is an error to show.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>Loads the stored settings. Problems are reported in <see cref="ErrorMessage"/>.</summary>
    /// <returns><c>true</c> when the settings were loaded.</returns>
    public bool Load()
    {
        try
        {
            UserSettings settings = _repository.Load();
            foreach (SettingsSection section in _sections)
                section.Load(settings);

            _isLoaded = true;
            ErrorMessage = null;
            return true;
        }
        catch (SettingsException ex)
        {
            LogLoadFailed(ex);
            ErrorMessage = Strings.LoadFailed(ex.Message);
            return false;
        }
    }

    /// <summary>Asks Windows whether the app starts automatically.</summary>
    public async Task LoadAutostartAsync()
    {
        General.StartsWithWindows = await _autostart.IsEnabledAsync();
        _isAutostartKnown = true;
    }

    /// <summary>
    /// Saves the settings. Values that are not shown in the window keep their stored value.
    /// Problems are reported in <see cref="ErrorMessage"/>.
    /// </summary>
    /// <returns><c>true</c> when the settings were saved.</returns>
    public async Task<bool> SaveAsync()
    {
        // The fields are still empty. Saving them would overwrite everything, so the user first
        // gets to see the stored values.
        if (!_isLoaded)
        {
            Load();
            return false;
        }

        ErrorMessage = _sections.Select(section => section.GetError()).FirstOrDefault(error => error is not null);
        if (HasError)
            return false;

        try
        {
            // Loaded again, so changes made outside this window in the meantime survive. If this
            // fails, nothing is written and the stored settings stay as they are.
            UserSettings updated = _sections.Aggregate(
                _repository.Load(), (settings, section) => section.Apply(settings));

            if (FindInvalidValue(updated) is { } problem)
            {
                ErrorMessage = Strings.SettingsInvalid(problem);
                return false;
            }

            _repository.Save(updated);
        }
        catch (SettingsException ex)
        {
            LogSaveFailed(ex);
            ErrorMessage = Strings.SaveFailed(ex.Message);
            return false;
        }

        return await SaveAutostartAsync();
    }

    /// <summary>
    /// Checks the settings with the same rules as the start of the app. Previously an emptied
    /// number box let a waiting time through that was shorter than the other one. It was saved,
    /// and the app refused to start the next time.
    /// </summary>
    private static string? FindInvalidValue(UserSettings settings)
    {
        object[] options =
        [
            settings.General,
            settings.Duck,
            settings.Publishers.SystemMonitor,
            settings.Publishers.Weather,
            settings.Notifications,
            settings.DoNotDisturb,
            settings.Focus,
            settings.Hotkeys,
            settings.Chat,
            settings.Broker,
        ];

        foreach (object item in options)
        {
            List<ValidationResult> results = [];
            if (!Validator.TryValidateObject(item, new ValidationContext(item), results, validateAllProperties: true))
                return results[0].ErrorMessage ?? item.GetType().Name;
        }

        return null;
    }

    private async Task<bool> SaveAutostartAsync()
    {
        // Saving before Windows has answered must not turn the automatic start off.
        if (!_isAutostartKnown)
            return true;

        bool wanted = General.StartsWithWindows;
        if (wanted == await _autostart.IsEnabledAsync() || wanted == await _autostart.SetEnabledAsync(wanted))
            return true;

        General.StartsWithWindows = !wanted;
        ErrorMessage = Strings.ErrorAutostart;
        return false;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The settings could not be loaded")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The settings could not be saved")]
    private partial void LogSaveFailed(Exception exception);
}
