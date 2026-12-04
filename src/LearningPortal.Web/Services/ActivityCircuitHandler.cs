using System.Security.Claims;
using LearningPortal.Core.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace LearningPortal.Web.Services;

// Marks the signed-in person as active whenever their browser talks to the app (clicks, typing,
// navigation). UserActivityService throttles the database writes; the write itself runs in the
// background so it never delays the interaction. One handler per circuit (scoped): it keeps the
// circuit's auth state and follows its changes instead of asking for it on every interaction.
public sealed class ActivityCircuitHandler : CircuitHandler, IDisposable
{
    private readonly AuthenticationStateProvider _auth;
    private readonly UserActivityService _activity;
    private readonly ILogger<ActivityCircuitHandler> _logger;
    private Task<AuthenticationState>? _state;

    public ActivityCircuitHandler(
        AuthenticationStateProvider auth, UserActivityService activity, ILogger<ActivityCircuitHandler> logger)
    {
        _auth = auth;
        _activity = activity;
        _logger = logger;
        _auth.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next) => async context =>
    {
        _ = RecordAsync();
        await next(context);
    };

    private void OnAuthenticationStateChanged(Task<AuthenticationState> state) => _state = state;

    private async Task RecordAsync()
    {
        try
        {
            var state = await (_state ??= _auth.GetAuthenticationStateAsync());
            if (state.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId)
                await _activity.RecordActivityAsync(userId);
        }
        catch (Exception ex)
        {
            _state = null; // ask again next time instead of keeping a failed lookup
            _logger.LogWarning(ex, "Couldn't record user activity");
        }
    }

    public void Dispose() => _auth.AuthenticationStateChanged -= OnAuthenticationStateChanged;
}
