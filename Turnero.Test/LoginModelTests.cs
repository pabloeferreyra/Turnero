using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using Turnero.Web.Areas.Identity.Pages.Account;
using Turnero.Web.Services;
using Xunit;

namespace Turnero.Test;

public class LoginModelTests
{
    private sealed record LoginTestContext(
        LoginModel Model,
        Mock<IFirebaseAuthService> Firebase,
        Mock<ITurnstileVerificationService> Turnstile);

    private static LoginTestContext CreateContext(TurnstileVerificationResult? turnstileResult = null)
    {
        var userManager = new Mock<UserManager<IdentityUser>>(
            Mock.Of<IUserStore<IdentityUser>>(),
            null!, null!, null!, null!, null!, null!, null!, null!);
        var roleManager = new Mock<RoleManager<IdentityRole>>(
            Mock.Of<IRoleStore<IdentityRole>>(),
            null!, null!, null!, null!);
        var signInManager = new Mock<SignInManager<IdentityUser>>(
            userManager.Object,
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<IdentityUser>>(),
            null!,
            NullLogger<SignInManager<IdentityUser>>.Instance,
            Mock.Of<IAuthenticationSchemeProvider>(),
            Mock.Of<IUserConfirmation<IdentityUser>>());

        var firebase = new Mock<IFirebaseAuthService>();
        firebase
            .Setup(x => x.LoginAsync(It.IsAny<UserLoginRequestDTO>()))
            .ReturnsAsync(new FirebaseSessionDto());

        var turnstile = new Mock<ITurnstileVerificationService>();
        turnstile
            .Setup(x => x.VerifyAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(turnstileResult
                ?? new TurnstileVerificationResult(TurnstileVerificationOutcome.Verified));

        var model = new LoginModel(
            signInManager.Object,
            NullLogger<LoginModel>.Instance,
            userManager.Object,
            roleManager.Object,
            firebase.Object,
            turnstile.Object)
        {
            PageContext = new PageContext(new ActionContext(
                new DefaultHttpContext(),
                new RouteData(),
                new PageActionDescriptor())),
            Input = new LoginModel.InputModel
            {
                User = "usuario",
                Password = "secreto"
            },
            TurnstileToken = "valid-token"
        };

        return new LoginTestContext(model, firebase, turnstile);
    }

    [Fact]
    public async Task DisabledTurnstileKeepsLoginBehavior()
    {
        var ctx = CreateContext(new TurnstileVerificationResult(TurnstileVerificationOutcome.Disabled));

        var result = await ctx.Model.OnPostAsync("/Turns");

        Assert.IsType<PageResult>(result);
        ctx.Firebase.Verify(x => x.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Once);
        Assert.DoesNotContain(
            ctx.Model.ModelState.Values.SelectMany(v => v.Errors),
            e => e.ErrorMessage.Contains("validación de seguridad"));
        Assert.Equal(200, ctx.Model.HttpContext.Response.StatusCode);
    }

    [Fact]
    public async Task EnabledTurnstileWithValidTokenRunsFirebaseLogin()
    {
        var ctx = CreateContext(new TurnstileVerificationResult(TurnstileVerificationOutcome.Verified));

        var result = await ctx.Model.OnPostAsync("/Turns");

        Assert.IsType<PageResult>(result);
        ctx.Firebase.Verify(x => x.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Once);
        ctx.Turnstile.Verify(
            x => x.VerifyAsync("valid-token", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task MissingTokenIsRejectedWithoutRunningFirebase()
    {
        var ctx = CreateContext(new TurnstileVerificationResult(TurnstileVerificationOutcome.MissingToken));
        ctx.Model.TurnstileToken = null;

        var result = await ctx.Model.OnPostAsync("/Turns");

        Assert.IsType<PageResult>(result);
        ctx.Firebase.Verify(x => x.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Never);
        Assert.Contains(
            ctx.Model.ModelState.Values.SelectMany(v => v.Errors),
            e => e.ErrorMessage == "No pudimos verificar la validación de seguridad. Volvé a intentarlo.");
    }

    [Fact]
    public async Task InvalidTokenIsRejectedWithoutRunningFirebase()
    {
        var ctx = CreateContext(new TurnstileVerificationResult(TurnstileVerificationOutcome.Invalid));

        var result = await ctx.Model.OnPostAsync("/Turns");

        Assert.IsType<PageResult>(result);
        ctx.Firebase.Verify(x => x.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Never);
        Assert.Contains(
            ctx.Model.ModelState.Values.SelectMany(v => v.Errors),
            e => e.ErrorMessage == "No pudimos verificar la validación de seguridad. Volvé a intentarlo.");
    }

    [Fact]
    public async Task UnavailableCloudflareReturns503WithoutRunningFirebase()
    {
        var ctx = CreateContext(new TurnstileVerificationResult(TurnstileVerificationOutcome.Unavailable));

        var result = await ctx.Model.OnPostAsync("/Turns");

        Assert.IsType<PageResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, ctx.Model.HttpContext.Response.StatusCode);
        ctx.Firebase.Verify(x => x.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Never);
        Assert.Contains(
            ctx.Model.ModelState.Values.SelectMany(v => v.Errors),
            e => e.ErrorMessage == "El servicio de validación de seguridad no está disponible en este momento. Intentá nuevamente más tarde.");
    }

    [Fact]
    public async Task MisconfiguredTurnstileReturns503WithoutRunningFirebase()
    {
        var ctx = CreateContext(new TurnstileVerificationResult(TurnstileVerificationOutcome.Misconfigured));

        var result = await ctx.Model.OnPostAsync("/Turns");

        Assert.IsType<PageResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, ctx.Model.HttpContext.Response.StatusCode);
        ctx.Firebase.Verify(x => x.LoginAsync(It.IsAny<UserLoginRequestDTO>()), Times.Never);
    }

    [Fact]
    public void TurnstileOptionsHasSiteKeyAndKeepsExistingProperties()
    {
        var options = new TurnstileOptions
        {
            Enabled = true,
            SiteKey = "site-key",
            SecretKey = "secret-key",
            Hostname = "example.com"
        };

        Assert.Equal("site-key", options.SiteKey);
        Assert.Equal("secret-key", options.SecretKey);
        Assert.Equal("example.com", options.Hostname);
        Assert.True(options.Enabled);
    }
}
