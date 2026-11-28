using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace PreviewHost;

/// <summary>Everyone is signed in, because the preview has nothing to protect.</summary>
internal sealed class PreviewAuthentication : AuthenticationStateProvider
{
    public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("preview"))));
}
