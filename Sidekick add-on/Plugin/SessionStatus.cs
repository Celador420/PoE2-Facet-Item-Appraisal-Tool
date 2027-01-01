using Sidekick.Apis.Poe.Trade.Authentication;
using Sidekick.Common.Ui.Localization;

namespace Sidekick.Modules.Items.Authentication;

// Read only the state and expiry exposed by Sidekick. A new process or
// version must not start a sign-in, copy cookies or prolong an expired token.
public partial class AuthenticationStatus
{
    private Timer? refreshTimer;
    private AuthenticationState? CurrentState;
    private string? TokenRemainingString, ExpiryHint;
    private bool expired, disposed, pending;
    private int revision;

    protected override Task OnInitializedAsync()
    {
        AuthenticationService.OnStateChanged += OnChanged;
        refreshTimer = new Timer(_ => OnChanged(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        return Refresh();
    }

    private void OnChanged()
    {
        if (!disposed) _ = InvokeAsync(Refresh);
    }

    private async Task Refresh()
    {
        if (disposed) return;
        var current = ++revision;
        AuthenticationState state;
        try { state = await AuthenticationService.GetCurrentState(); }
        catch (Exception) { return; } // A failed state read is not a sign-out.
        DateTimeOffset? until = null;
        if (state != AuthenticationState.InProgress)
        {
            try { until = await AuthenticationService.GetExpiration(); }
            catch (Exception) { /* A missing timestamp must not invalidate a working session. */ }
        }
        if (disposed || current != revision) return;
        var now = DateTimeOffset.UtcNow;
        expired = until > DateTimeOffset.UnixEpoch && until <= now && state != AuthenticationState.InProgress;
        CurrentState = expired ? AuthenticationState.Unauthenticated : state;
        TokenRemainingString = ExpiryHint = null;
        if (state == AuthenticationState.Authenticated && until is {} end && end > now)
        {
            var minutes = (long)Math.Ceiling((end - now).TotalMinutes);
            var english = UiResources.Authenticated.ToString() == "Authenticated";
            TokenRemainingString = $" ({minutes/60:00}:{minutes%60:00}" + (english ? " left)" : ")");
            ExpiryHint = english
                ? $"Saved in your Windows profile until {end.LocalDateTime:g} (local time). Click to sign in again."
                : end.LocalDateTime.ToString("g");
        }
        StateHasChanged();
    }

    private async Task SignIn()
    {
        // The native service queues a second browser if called twice.
        if (pending || disposed || CurrentState == AuthenticationState.InProgress) return;
        pending = true;
        try { await AuthenticationService.Authenticate(true); }
        finally { pending = false; }
    }

    public void Dispose()
    {
        disposed = true;
        refreshTimer?.Dispose();
        AuthenticationService.OnStateChanged -= OnChanged;
    }
}
