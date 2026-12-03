using DeskDuck.Core.Common;
using Microsoft.Extensions.Hosting;

namespace DeskDuck.Core.Features.DoNotDisturb;

/// <summary>
/// Combines the choice of the user, focus phases, the quiet time and full-screen applications.
/// It checks regularly, so it also ends on its own. The choice of the user survives a restart.
/// </summary>
public sealed class DoNotDisturbService : BackgroundService, IDoNotDisturb
{
    /// <summary>The time between two checks.</summary>
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private readonly LiveOptions<DoNotDisturbOptions> _options;
    private readonly IFullScreenDetector _fullScreen;
    private readonly IDocumentStore<DoNotDisturbDocument> _store;
    private readonly TimeProvider _timeProvider;

    private DoNotDisturbByUser? _byUser;
    private bool _isFocusing;
    private bool _isAutomaticOff;
    private DoNotDisturbState _state = new DoNotDisturbOff();

    /// <summary>
    /// Initializes a new instance of the <see cref="DoNotDisturbService"/> class with the stored choice.
    /// </summary>
    /// <param name="options">The automatic reasons.</param>
    /// <param name="fullScreen">Detects full-screen applications.</param>
    /// <param name="store">Keeps the choice of the user.</param>
    /// <param name="timeProvider">The clock.</param>
    public DoNotDisturbService(
        LiveOptions<DoNotDisturbOptions> options,
        IFullScreenDetector fullScreen,
        IDocumentStore<DoNotDisturbDocument> store,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);

        _options = options;
        _fullScreen = fullScreen;
        _store = store;
        _timeProvider = timeProvider;

        DoNotDisturbDocument stored = store.Load();
        _byUser = stored.IsOn ? new DoNotDisturbByUser(stored.Until) : null;
        Refresh();
    }

    /// <inheritdoc/>
    public event Action? Changed;

    /// <inheritdoc/>
    public DoNotDisturbState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    /// <inheritdoc/>
    public void TurnOn(TimeSpan? duration = null) => Update(() =>
        _byUser = new DoNotDisturbByUser(duration is { } time ? _timeProvider.GetLocalNow() + time : null));

    /// <inheritdoc/>
    public void TurnOff() => Update(() =>
    {
        _byUser = null;
        _isFocusing = false;
        _isAutomaticOff = true;
    });

    /// <inheritdoc/>
    public void SetFocus(bool isFocusing) => Update(() => _isFocusing = isFocusing);

    /// <inheritdoc/>
    public void Refresh() => Update(() => { });

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Captured before the check: a change during the check ends the wait below at once.
            // Captured afterwards, such a change was only noticed at the next check.
            OptionsSnapshot<DoNotDisturbOptions> snapshot = _options.Capture();
            Refresh();
            await snapshot.WaitForChangeAsync(CheckInterval, _timeProvider, stoppingToken);
        }
    }

    private void Update(Action change)
    {
        // Asked before the lock is taken, because the answer comes from another application.
        bool isFullScreen = _options.Value.DuringFullScreen && _fullScreen.IsFullScreen();

        lock (_lock)
        {
            DoNotDisturbByUser? before = _byUser;
            change();

            DoNotDisturbState state = GetState(isFullScreen);
            if (before != _byUser)
                _store.Save(new DoNotDisturbDocument { IsOn = _byUser is not null, Until = _byUser?.Until });

            if (state == _state)
                return;

            _state = state;
        }

        Changed?.Invoke();
    }

    private DoNotDisturbState GetState(bool isFullScreen)
    {
        DateTimeOffset now = _timeProvider.GetLocalNow();

        if (_byUser?.Until <= now)
            _byUser = null;

        DoNotDisturbState? automatic = GetAutomaticState(now, isFullScreen);
        if (automatic is null)
            _isAutomaticOff = false;

        if (_byUser is not null)
            return _byUser;

        if (_isFocusing)
            return new DoNotDisturbByFocus();

        return automatic is null || _isAutomaticOff ? new DoNotDisturbOff() : automatic;
    }

    private DoNotDisturbState? GetAutomaticState(DateTimeOffset now, bool isFullScreen)
    {
        DoNotDisturbOptions options = _options.Value;
        if (options.IsQuietTime(TimeOnly.FromDateTime(now.DateTime)))
            return new DoNotDisturbBySchedule(GetNext(now, options.ScheduleEnd));

        return isFullScreen ? new DoNotDisturbByFullScreen() : null;
    }

    private DateTimeOffset GetNext(DateTimeOffset now, TimeOnly time)
    {
        DateTime next = now.Date + time.ToTimeSpan();
        if (next <= now.DateTime)
            next = next.AddDays(1);

        // The offset can be different at that time because of daylight saving time.
        return new DateTimeOffset(next, _timeProvider.LocalTimeZone.GetUtcOffset(next));
    }
}

/// <summary>The stored choice of the user.</summary>
public sealed class DoNotDisturbDocument
{
    /// <summary>Gets a value indicating whether the user turned it on.</summary>
    public bool IsOn { get; init; }

    /// <summary>Gets the time when it ends, or <c>null</c>.</summary>
    public DateTimeOffset? Until { get; init; }
}
