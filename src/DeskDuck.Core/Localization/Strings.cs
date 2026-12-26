using System.Resources;
using System.Runtime.CompilerServices;

namespace DeskDuck.Core.Localization;

/// <summary>
/// All texts for the user in the current language. Each member belongs to the entry with the same
/// name in the Strings.*.resx files. English is the fallback. The comments show the English text.
/// A test makes sure that every language has every text with the same placeholders.
/// </summary>
public static class Strings
{
    private static readonly ResourceManager Resources = new(typeof(Strings));

    // Buttons and general words

    /// <summary>Save</summary>
    public static string Save => Get();

    /// <summary>Cancel</summary>
    public static string Cancel => Get();

    /// <summary>Add</summary>
    public static string Add => Get();

    /// <summary>Start</summary>
    public static string Start => Get();

    /// <summary>Pause</summary>
    public static string Pause => Get();

    /// <summary>Continue</summary>
    public static string Continue => Get();

    /// <summary>Skip</summary>
    public static string Skip => Get();

    /// <summary>Reset</summary>
    public static string Reset => Get();

    /// <summary>Default</summary>
    public static string Standard => Get();

    /// <summary>On</summary>
    public static string On => Get();

    /// <summary>Off</summary>
    public static string Off => Get();

    /// <summary>Delete “{0}”</summary>
    /// <param name="name">A part of the text.</param>
    public static string DeleteItem(string name) =>
        Format(Get(), name);

    // Menu and windows

    /// <summary>Chat with AI</summary>
    public static string Chat => Get();

    /// <summary>Notifications</summary>
    public static string Notifications => Get();

    /// <summary>Focus and reminders</summary>
    public static string Timers => Get();

    /// <summary>Settings</summary>
    public static string Settings => Get();

    /// <summary>Stand still</summary>
    public static string StandStill => Get();

    /// <summary>Bring to the center</summary>
    public static string BringBack => Get();

    /// <summary>Exit</summary>
    public static string Exit => Get();

    /// <summary>{0} min</summary>
    /// <param name="minutes">A part of the text.</param>
    public static string ForMinutes(int minutes) =>
        Format(Get(), minutes);

    /// <summary>{0} h</summary>
    /// <param name="hours">A part of the text.</param>
    public static string ForHours(int hours) =>
        Format(Get(), hours);

    // Do not disturb

    /// <summary>Do not disturb</summary>
    public static string DoNotDisturb => Get();

    /// <summary>Do not disturb for …</summary>
    public static string DoNotDisturbFor => Get();

    /// <summary>Notifications are shown.</summary>
    public static string DoNotDisturbOff => Get();

    /// <summary>On until you turn it off.</summary>
    public static string DoNotDisturbOn => Get();

    /// <summary>On until {0:t}.</summary>
    /// <param name="until">A part of the text.</param>
    public static string DoNotDisturbUntil(DateTimeOffset until) =>
        Format(Get(), until);

    /// <summary>On while the focus time is running.</summary>
    public static string DoNotDisturbFocus => Get();

    /// <summary>Quiet time until {0:t}.</summary>
    /// <param name="until">A part of the text.</param>
    public static string DoNotDisturbSchedule(DateTimeOffset until) =>
        Format(Get(), until);

    /// <summary>On while a full-screen app is running.</summary>
    public static string DoNotDisturbFullScreen => Get();

    /// <summary>Duration in minutes</summary>
    public static string DoNotDisturbMinutes => Get();

    /// <summary>Missed during “Do not disturb”: {0}. You can find them under “Notifications”.</summary>
    /// <param name="count">A part of the text.</param>
    public static string MissedNotifications(int count) =>
        Format(Get(), count);

    // Notifications

    /// <summary>Notification</summary>
    public static string Notification => Get();

    /// <summary>Close notification</summary>
    public static string CloseNotification => Get();

    /// <summary>Close all</summary>
    public static string CloseAll => Get();

    /// <summary>Close all ({0})</summary>
    /// <param name="count">A part of the text.</param>
    public static string CloseAllCount(int count) =>
        Format(Get(), count);

    /// <summary>Open {0}</summary>
    /// <param name="host">A part of the text.</param>
    public static string OpenWebsite(string host) =>
        Format(Get(), host);

    /// <summary>Clear history</summary>
    public static string ClearHistory => Get();

    /// <summary>All notifications appear here, including missed ones.</summary>
    public static string HistoryEmpty => Get();

    /// <summary>{0:g}</summary>
    /// <param name="time">A part of the text.</param>
    public static string HistoryShown(DateTimeOffset time) =>
        Format(Get(), time);

    /// <summary>{0:g} · not shown</summary>
    /// <param name="time">A part of the text.</param>
    public static string HistoryMissed(DateTimeOffset time) =>
        Format(Get(), time);

    /// <summary>{0:g} · muted</summary>
    /// <param name="time">A part of the text.</param>
    public static string HistoryMuted(DateTimeOffset time) =>
        Format(Get(), time);

    /// <summary>Rule for “{0}”</summary>
    /// <param name="source">A part of the text.</param>
    public static string RuleFor(string source) =>
        Format(Get(), source);

    /// <summary>Normal</summary>
    public static string ModeNormal => Get();

    /// <summary>Important</summary>
    public static string ModeImportant => Get();

    /// <summary>Muted</summary>
    public static string ModeMuted => Get();

    /// <summary>Notifications from “{0}” are shown normally again.</summary>
    /// <param name="source">A part of the text.</param>
    public static string RuleNormal(string source) =>
        Format(Get(), source);

    /// <summary>Notifications from “{0}” come first and also appear during “Do not disturb”.</summary>
    /// <param name="source">A part of the text.</param>
    public static string RuleImportant(string source) =>
        Format(Get(), source);

    /// <summary>Notifications from “{0}” only appear in the history.</summary>
    /// <param name="source">A part of the text.</param>
    public static string RuleMuted(string source) =>
        Format(Get(), source);

    // System warnings and weather

    /// <summary>System warning</summary>
    public static string SystemWarning => Get();

    /// <summary>Battery low: {0:F0}% (limit: {1}%)</summary>
    /// <param name="value">A part of the text.</param>
    /// <param name="limit">A part of the text.</param>
    public static string BatteryLow(double value, int limit) =>
        Format(Get(), value, limit);

    /// <summary>High processor load: {0:F0}% (limit: {1}%)</summary>
    /// <param name="value">A part of the text.</param>
    /// <param name="limit">A part of the text.</param>
    public static string CpuHigh(double value, int limit) =>
        Format(Get(), value, limit);

    /// <summary>Memory almost full: {0:F0}% (limit: {1}%)</summary>
    /// <param name="value">A part of the text.</param>
    /// <param name="limit">A part of the text.</param>
    public static string MemoryHigh(double value, int limit) =>
        Format(Get(), value, limit);

    /// <summary>Weather</summary>
    public static string Weather => Get();

    /// <summary>{0}: {1:F1} °C, {2}</summary>
    /// <param name="city">A part of the text.</param>
    /// <param name="temperature">A part of the text.</param>
    /// <param name="description">A part of the text.</param>
    public static string WeatherNow(string city, double temperature, string description) =>
        Format(Get(), city, temperature, description);

    /// <summary>OpenWeatherMap rejected the API key. Please check it in the settings. New keys can take some time to …</summary>
    public static string WeatherKeyRejected => Get();

    /// <summary>OpenWeatherMap does not know the city “{0}”. Please check it in the settings.</summary>
    /// <param name="city">A part of the text.</param>
    public static string WeatherCityNotFound(string city) =>
        Format(Get(), city);

    /// <summary>Unknown</summary>
    public static string WeatherUnknown => Get();

    // Notifications from other programs

    /// <summary>RabbitMQ cannot be reached. Notifications from other programs arrive once it is connected. DeskDuck’s own …</summary>
    public static string BrokerOffline => Get();

    /// <summary>RabbitMQ is connected again.</summary>
    public static string BrokerOnline => Get();

    /// <summary>The login to RabbitMQ failed. Please check the user name and password in the settings.</summary>
    public static string BrokerLoginFailed => Get();

    /// <summary>The connection to RabbitMQ was not opened because it would not be encrypted. Please turn on TLS in the …</summary>
    public static string BrokerUnencrypted => Get();

    /// <summary>The certificate of RabbitMQ is not trusted. Please check the server and the certificate file in the settings.</summary>
    public static string BrokerCertificate => Get();

    /// <summary>A saved password or key can no longer be read. Please enter it again in the settings.</summary>
    public static string SecretUnreadable => Get();

    /// <summary>The hotkey {0} is already in use. You can choose another one in the settings.</summary>
    /// <param name="hotkey">A part of the text.</param>
    public static string HotkeyUnavailable(string hotkey) =>
        Format(Get(), hotkey);

    // Chat

    /// <summary>Chat with DeskDuck</summary>
    public static string ChatTitle => Get();

    /// <summary>Quack! Hi, I’m your AI assistant. How can I help you?</summary>
    public static string ChatGreeting => Get();

    /// <summary>You are DeskDuck, a friendly and helpful AI in the shape of a duck that lives on the desktop. Answer every …</summary>
    public static string ChatPrompt => Get();

    /// <summary>Write a message …</summary>
    public static string ChatPlaceholder => Get();

    /// <summary>Message</summary>
    public static string ChatMessage => Get();

    /// <summary>Send</summary>
    public static string ChatSend => Get();

    /// <summary>Stop</summary>
    public static string ChatStop => Get();

    /// <summary>Model</summary>
    public static string ChatModel => Get();

    /// <summary>Default model</summary>
    public static string ChatDefaultModel => Get();

    /// <summary>Connect again</summary>
    public static string ChatReconnect => Get();

    /// <summary>New chat</summary>
    public static string NewChat => Get();

    /// <summary>Earlier chats</summary>
    public static string ChatConversations => Get();

    /// <summary>Connecting …</summary>
    public static string ChatConnecting => Get();

    /// <summary>Online</summary>
    public static string ChatOnline => Get();

    /// <summary>Offline – is Ollama running?</summary>
    public static string ChatOffline => Get();

    /// <summary>No model installed</summary>
    public static string ChatNoModel => Get();

    /// <summary>DeskDuck is thinking …</summary>
    public static string ChatThinking => Get();

    /// <summary>DeskDuck is checking: {0}</summary>
    /// <param name="name">A part of the text.</param>
    public static string ChatUsesTool(string name) =>
        Format(Get(), name);

    /// <summary>I can’t reach my brain (Ollama) right now. Is Ollama running?</summary>
    public static string ChatUnavailable => Get();

    /// <summary>The model “{0}” is not installed. You can download it with “ollama pull {0}”.</summary>
    /// <param name="model">A part of the text.</param>
    public static string ChatModelMissing(string model) =>
        Format(Get(), model);

    /// <summary>I won’t send our chat to {0} without encryption, because others on the network could read it. …</summary>
    /// <param name="host">A part of the text.</param>
    public static string ChatUnencrypted(string host) =>
        Format(Get(), host);

    /// <summary>Quack … Ollama could not finish its answer. There may not be enough memory for the model.</summary>
    public static string ChatReplyFailed => Get();

    /// <summary>Quack … I did not get an answer.</summary>
    public static string ChatEmptyReply => Get();

    /// <summary>Battery level</summary>
    public static string ToolBattery => Get();

    /// <summary>Processor and memory</summary>
    public static string ToolSystemLoad => Get();

    // Focus timer and reminders

    /// <summary>Focus timer</summary>
    public static string FocusTimer => Get();

    /// <summary>Ready</summary>
    public static string FocusReady => Get();

    /// <summary>Focus</summary>
    public static string FocusPhase => Get();

    /// <summary>Short break</summary>
    public static string ShortBreak => Get();

    /// <summary>Long break</summary>
    public static string LongBreak => Get();

    /// <summary>{0} of {1} rounds done</summary>
    /// <param name="done">A part of the text.</param>
    /// <param name="total">A part of the text.</param>
    public static string FocusRounds(int done, int total) =>
        Format(Get(), done, total);

    /// <summary>Focus time: {0} min. Good luck!</summary>
    /// <param name="minutes">A part of the text.</param>
    public static string FocusStarted(int minutes) =>
        Format(Get(), minutes);

    /// <summary>Focus time: {0} min. Until the break, other notifications go to the history.</summary>
    /// <param name="minutes">A part of the text.</param>
    public static string FocusStartedQuiet(int minutes) =>
        Format(Get(), minutes);

    /// <summary>Short break: {0} min. Time to stretch.</summary>
    /// <param name="minutes">A part of the text.</param>
    public static string ShortBreakStarted(int minutes) =>
        Format(Get(), minutes);

    /// <summary>Well done! Long break: {0} min.</summary>
    /// <param name="minutes">A part of the text.</param>
    public static string LongBreakStarted(int minutes) =>
        Format(Get(), minutes);

    /// <summary>The break is over. Ready for the next round?</summary>
    public static string BreakFinished => Get();

    /// <summary>{0}: {1} left</summary>
    /// <param name="phase">A part of the text.</param>
    /// <param name="time">A part of the text.</param>
    public static string FocusCountdown(string phase, string time) =>
        Format(Get(), phase, time);

    /// <summary>{0}, paused: {1} left</summary>
    /// <param name="phase">A part of the text.</param>
    /// <param name="time">A part of the text.</param>
    public static string FocusCountdownPaused(string phase, string time) =>
        Format(Get(), phase, time);

    /// <summary>Show the remaining time above the character</summary>
    public static string ShowFocusCountdown => Get();

    /// <summary>Focus (min)</summary>
    public static string FocusMinutes => Get();

    /// <summary>Short break (min)</summary>
    public static string BreakMinutes => Get();

    /// <summary>Long break (min)</summary>
    public static string LongBreakMinutes => Get();

    /// <summary>Rounds until then</summary>
    public static string RoundsUntilLongBreak => Get();

    /// <summary>Do not disturb while focusing</summary>
    public static string FocusDoNotDisturb => Get();

    /// <summary>Reminder</summary>
    public static string Reminder => Get();

    /// <summary>Reminders</summary>
    public static string Reminders => Get();

    /// <summary>What should I remind you of?</summary>
    public static string ReminderPlaceholder => Get();

    /// <summary>In … minutes</summary>
    public static string ReminderInMinutes => Get();

    /// <summary>At a time</summary>
    public static string ReminderAtTime => Get();

    /// <summary>Repeat</summary>
    public static string ReminderRepeat => Get();

    /// <summary>No reminders yet</summary>
    public static string NoReminders => Get();

    /// <summary>Once</summary>
    public static string RepeatOnce => Get();

    /// <summary>Daily</summary>
    public static string RepeatDaily => Get();

    /// <summary>Monday to Friday</summary>
    public static string RepeatWeekdays => Get();

    /// <summary>Weekly</summary>
    public static string RepeatWeekly => Get();

    /// <summary>{0:g}</summary>
    /// <param name="time">A part of the text.</param>
    public static string DueOnce(DateTimeOffset time) =>
        Format(Get(), time);

    /// <summary>{0:g} · {1}</summary>
    /// <param name="time">A part of the text.</param>
    /// <param name="repeat">A part of the text.</param>
    public static string DueRepeated(DateTimeOffset time, string repeat) =>
        Format(Get(), time, repeat);

    /// <summary>{0} (was due: {1:g})</summary>
    /// <param name="text">A part of the text.</param>
    /// <param name="time">A part of the text.</param>
    public static string LateReminder(string text, DateTimeOffset time) =>
        Format(Get(), text, time);

    // Characters

    /// <summary>Duck</summary>
    public static string CharacterDuck => Get();

    /// <summary>Pixel duck</summary>
    public static string CharacterPixelDuck => Get();

    /// <summary>Cat</summary>
    public static string CharacterCat => Get();

    /// <summary>Dog</summary>
    public static string CharacterDog => Get();

    /// <summary>Rabbit</summary>
    public static string CharacterRabbit => Get();

    /// <summary>Penguin</summary>
    public static string CharacterPenguin => Get();

    /// <summary>Frog</summary>
    public static string CharacterFrog => Get();

    // Settings: pages

    /// <summary>General</summary>
    public static string PageGeneral => Get();

    /// <summary>Character</summary>
    public static string PageCharacter => Get();

    /// <summary>Warnings and weather</summary>
    public static string PagePublishers => Get();

    /// <summary>Other programs</summary>
    public static string PageBroker => Get();

    /// <summary>Hotkeys</summary>
    public static string PageHotkeys => Get();

    // Settings: general

    /// <summary>Language</summary>
    public static string Language => Get();

    /// <summary>Windows language</summary>
    public static string WindowsLanguage => Get();

    /// <summary>Open windows use the new language after you reopen them.</summary>
    public static string LanguageHint => Get();

    /// <summary>Start with Windows</summary>
    public static string StartWithWindows => Get();

    /// <summary>Show coordinates</summary>
    public static string ShowCoordinates => Get();

    /// <summary>Save chats</summary>
    public static string SaveConversations => Get();

    /// <summary>When it is off, new chats are not saved. Saved chats stay in the chat window until you delete them there.</summary>
    public static string SaveConversationsHint => Get();

    /// <summary>The AI may check battery, load and weather</summary>
    public static string UseChatTools => Get();

    /// <summary>It can only read these values. For the weather, the city is sent to OpenWeatherMap.</summary>
    public static string UseChatToolsHint => Get();

    // Settings: character

    /// <summary>Your own characters</summary>
    public static string OwnCharacters => Get();

    /// <summary>Create a subfolder for each character with these files: idle.gif (required), walk-left.gif, walk-right.gif …</summary>
    public static string OwnCharactersHint => Get();

    /// <summary>Open folder</summary>
    public static string OpenFolder => Get();

    /// <summary>Reload</summary>
    public static string Refresh => Get();

    /// <summary>Movement</summary>
    public static string Movement => Get();

    /// <summary>Speed</summary>
    public static string Speed => Get();

    /// <summary>Shortest wait (seconds)</summary>
    public static string MinWait => Get();

    /// <summary>Longest wait (seconds)</summary>
    public static string MaxWait => Get();

    // Settings: notifications

    /// <summary>Display time (seconds)</summary>
    public static string DisplaySeconds => Get();

    /// <summary>Rules for senders</summary>
    public static string SenderRules => Get();

    /// <summary>“Important” comes first and also appears during “Do not disturb”. “Muted” only appears in the history.</summary>
    public static string SenderRulesHint => Get();

    /// <summary>Name of the sender</summary>
    public static string NewSender => Get();

    /// <summary>Automatically for full screen and presentations</summary>
    public static string DuringFullScreen => Get();

    /// <summary>Daily quiet time</summary>
    public static string QuietTime => Get();

    /// <summary>From</summary>
    public static string QuietTimeFrom => Get();

    /// <summary>To</summary>
    public static string QuietTimeTo => Get();

    // Settings: warnings and weather

    /// <summary>Monitor the system</summary>
    public static string MonitorEnabled => Get();

    /// <summary>Check every … seconds</summary>
    public static string CheckInterval => Get();

    /// <summary>Warn when the battery is low</summary>
    public static string BatteryWarning => Get();

    /// <summary>Battery limit (%)</summary>
    public static string BatteryThreshold => Get();

    /// <summary>Warn about a high processor load</summary>
    public static string CpuWarning => Get();

    /// <summary>Processor limit (%)</summary>
    public static string CpuThreshold => Get();

    /// <summary>Only warn after … seconds</summary>
    public static string CpuSeconds => Get();

    /// <summary>Warn when the memory is full</summary>
    public static string MemoryWarning => Get();

    /// <summary>Memory limit (%)</summary>
    public static string MemoryThreshold => Get();

    /// <summary>Show the weather</summary>
    public static string WeatherEnabled => Get();

    /// <summary>Every … minutes</summary>
    public static string WeatherInterval => Get();

    /// <summary>OpenWeatherMap API key</summary>
    public static string ApiKey => Get();

    /// <summary>Stored in encrypted form. Only your Windows account on this computer can read it.</summary>
    public static string SecretHint => Get();

    /// <summary>City</summary>
    public static string City => Get();

    // Settings: other programs

    /// <summary>Receive notifications from other programs (RabbitMQ)</summary>
    public static string BrokerEnabled => Get();

    /// <summary>DeskDuck’s own notifications do not need RabbitMQ.</summary>
    public static string BrokerHint => Get();

    /// <summary>Server</summary>
    public static string HostName => Get();

    /// <summary>Port</summary>
    public static string Port => Get();

    /// <summary>User name</summary>
    public static string UserName => Get();

    /// <summary>Password</summary>
    public static string Password => Get();

    /// <summary>Queue</summary>
    public static string QueueName => Get();

    /// <summary>Encrypt the connection with TLS</summary>
    public static string UseTls => Get();

    /// <summary>Own certificate authority (PEM file, optional)</summary>
    public static string CaCertificate => Get();

    /// <summary>Without TLS, DeskDuck does not connect to other computers. Otherwise, the password and notifications could …</summary>
    public static string UnencryptedWarning => Get();

    // Settings: hotkeys

    /// <summary>Bring the character to the center</summary>
    public static string HotkeyBringBack => Get();

    /// <summary>Open the menu</summary>
    public static string HotkeyMenu => Get();

    /// <summary>Click the box and press the keys. Use Ctrl, Alt or the Windows key together with a letter, a digit or a …</summary>
    public static string HotkeyHint => Get();

    // Errors

    /// <summary>The shortest wait must not be longer than the longest one.</summary>
    public static string ErrorWaitingTimes => Get();

    /// <summary>The quiet time needs a different start and end.</summary>
    public static string ErrorQuietTime => Get();

    /// <summary>RabbitMQ needs a server, a user name and a queue.</summary>
    public static string ErrorBrokerFields => Get();

    /// <summary>The hotkey is not valid. Example: Ctrl+Alt+Shift+D</summary>
    public static string ErrorHotkey => Get();

    /// <summary>Both functions need different hotkeys.</summary>
    public static string ErrorSameHotkey => Get();

    /// <summary>Windows did not accept the change to the automatic start. All other settings are saved. You can change it …</summary>
    public static string ErrorAutostart => Get();

    /// <summary>The settings could not be loaded. {0}</summary>
    /// <param name="reason">A part of the text.</param>
    public static string LoadFailed(string reason) =>
        Format(Get(), reason);

    /// <summary>The settings were not saved. {0}</summary>
    /// <param name="reason">A part of the text.</param>
    public static string SaveFailed(string reason) =>
        Format(Get(), reason);

    /// <summary>The settings were not saved, because DeskDuck could not start with them: {0}</summary>
    /// <param name="problem">A part of the text.</param>
    public static string SettingsInvalid(string problem) =>
        Format(Get(), problem);

    /// <summary>DeskDuck could not be started.</summary>
    public static string AppStartFailed => Get();

    /// <summary>DeskDuck was closed because a service failed.</summary>
    public static string AppServiceFailed => Get();

    /// <summary>Invalid settings:  {0}</summary>
    /// <param name="details">A part of the text.</param>
    public static string InvalidSettings(string details) =>
        Format(Get(), details);

    /// <summary>Settings: {0} Logs: {1}</summary>
    /// <param name="settings">A part of the text.</param>
    /// <param name="logs">A part of the text.</param>
    public static string ErrorFiles(string settings, string logs) =>
        Format(Get(), settings, logs);

    private static string Get([CallerMemberName] string name = "") =>
        Resources.GetString(name, AppLanguage.Current) ?? name;

    private static string Format(string text, params ReadOnlySpan<object?> values) =>
        string.Format(AppLanguage.Current, text, values);
}
