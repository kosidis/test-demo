using Microsoft.Extensions.Logging.Abstractions;
using CustomerService.Domain.Identity;
using CustomerService.Application.Errors;
using CustomerService.Application.Identity;
using Moq;

namespace CustomerService.UnitTests.Services;

public class AuthServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 30, 0, TimeSpan.Zero);

    private readonly Mock<IUserRepository> _users = new(MockBehavior.Strict);
    private readonly Mock<ISessionStore> _sessions = new(MockBehavior.Strict);
    private readonly Mock<IPasswordCredentials> _hasher = new(MockBehavior.Strict);
    private readonly FixedTimeProvider _timeProvider = new(Now);
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _sut = new AuthService(_users.Object, _sessions.Object, _hasher.Object, _timeProvider, NullLogger<AuthService>.Instance);
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsTokenAndStoresOnlyHash()
    {
        var user = BuildUser();
        Session? stored = null;
        _users.Setup(u => u.FindByUsernameAsync("alice", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "secret"))
            .Returns(true);
        _sessions.Setup(s => s.AddAsync(It.IsAny<Session>(), It.IsAny<CancellationToken>()))
            .Callback<Session, CancellationToken>((session, _) => stored = session)
            .Returns(Task.CompletedTask);

        var result = await _sut.LoginAsync(new LoginCredentials("alice", "secret"), CancellationToken.None);

        Assert.Equal("alice", result.Username);
        Assert.Equal(Role.Viewer, result.Role);
        Assert.False(result.MustChangePassword);
        Assert.Equal(43, result.Token.Length);
        Assert.DoesNotContain('+', result.Token);
        Assert.DoesNotContain('/', result.Token);
        Assert.DoesNotContain('=', result.Token);
        Assert.NotNull(stored);
        Assert.Equal(AuthService.HashToken(result.Token), stored.TokenHash);
        Assert.NotEqual(result.Token, stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);
        Assert.Equal(user.Id, stored.UserId);
        Assert.Equal(Now, stored.Created);
    }

    [Fact]
    public async Task LoginAsync_UsernameWithPaddingAndCapitals_Normalises()
    {
        var user = BuildUser();
        _users.Setup(u => u.FindByUsernameAsync("alice", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "secret"))
            .Returns(true);
        _sessions.Setup(s => s.AddAsync(It.IsAny<Session>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.LoginAsync(new LoginCredentials("  AlIcE  ", "secret"), CancellationToken.None);

        Assert.Equal("alice", result.Username);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ThrowsUnauthorized()
    {
        var user = BuildUser();
        _users.Setup(u => u.FindByUsernameAsync("alice", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "nope"))
            .Returns(false);

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.LoginAsync(new LoginCredentials("alice", "nope"), CancellationToken.None));
    }

    [Fact]
    public async Task LoginAsync_UnknownUser_RunsHasherAndThrowsUnauthorized()
    {
        _users.Setup(u => u.FindByUsernameAsync("ghost", It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);
        _hasher.Setup(h => h.Verify(null, "whatever"))
            .Returns(false);

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.LoginAsync(new LoginCredentials("ghost", "whatever"), CancellationToken.None));

        _hasher.Verify(h => h.Verify(null, "whatever"), Times.Once);
    }

    [Fact]
    public async Task LoginAsync_PendingUser_ReturnsMustChangePasswordTrue()
    {
        var user = BuildUser(mustChange: true, role: Role.Admin);
        _users.Setup(u => u.FindByUsernameAsync("alice", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "secret"))
            .Returns(true);
        _sessions.Setup(s => s.AddAsync(It.IsAny<Session>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.LoginAsync(new LoginCredentials("alice", "secret"), CancellationToken.None);

        Assert.True(result.MustChangePassword);
        Assert.Equal(Role.Admin, result.Role);
    }

    [Fact]
    public async Task GetCurrentAsync_ExistingUser_ReturnsMappedResponse()
    {
        var user = BuildUser(mustChange: true);
        _users.Setup(u => u.FindByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var result = await _sut.GetCurrentAsync(user.Id, CancellationToken.None);

        Assert.Equal(new CurrentUserResponse("alice", Role.Viewer, true), result);
    }

    [Fact]
    public async Task GetCurrentAsync_MissingUser_ThrowsUnauthorized()
    {
        _users.Setup(u => u.FindByIdAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(() => _sut.GetCurrentAsync(9, CancellationToken.None));
    }

    [Fact]
    public async Task ChangePasswordAsync_WrongCurrent_ThrowsFieldValidationOnCurrentPassword()
    {
        var user = BuildUser();
        _users.Setup(u => u.FindByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "wrong"))
            .Returns(false);

        var ex = await Assert.ThrowsAsync<FieldValidationException>(
            () => _sut.ChangePasswordAsync(user.Id, new PasswordChange("wrong", "new-pass"), CancellationToken.None));

        Assert.Equal("currentPassword", ex.Field);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhitespaceNew_ThrowsFieldValidationOnNewPassword()
    {
        var user = BuildUser();
        _users.Setup(u => u.FindByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "secret"))
            .Returns(true);

        var ex = await Assert.ThrowsAsync<FieldValidationException>(
            () => _sut.ChangePasswordAsync(user.Id, new PasswordChange("secret", "   "), CancellationToken.None));

        Assert.Equal("newPassword", ex.Field);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangePasswordAsync_SameAsCurrent_ThrowsFieldValidationOnNewPassword(bool mustChange)
    {
        var user = BuildUser(mustChange: mustChange);
        _users.Setup(u => u.FindByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "secret"))
            .Returns(true);

        var ex = await Assert.ThrowsAsync<FieldValidationException>(
            () => _sut.ChangePasswordAsync(user.Id, new PasswordChange("secret", "secret"), CancellationToken.None));

        Assert.Equal("newPassword", ex.Field);
    }

    [Fact]
    public async Task ChangePasswordAsync_MissingUser_ThrowsUnauthorized()
    {
        _users.Setup(u => u.FindByIdAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.ChangePasswordAsync(9, new PasswordChange("a", "b"), CancellationToken.None));
    }

    [Fact]
    public async Task ChangePasswordAsync_Valid_StoresNewHashAndClearsFlag()
    {
        var user = BuildUser(mustChange: true);
        _users.Setup(u => u.FindByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify("old-hash", "secret"))
            .Returns(true);
        _hasher.Setup(h => h.Hash("brand-new")).Returns("new-hash");

        _users.Setup(u => u.UpdateAsync(user, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        await _sut.ChangePasswordAsync(user.Id, new PasswordChange("secret", "brand-new"), CancellationToken.None);

        Assert.Equal("new-hash", user.PasswordHash);
        Assert.False(user.MustChangePassword);
    }

    [Fact]
    public async Task ChangePasswordAsync_Valid_LeavesSessionsAlone()
    {
        var user = BuildUser();
        _users.Setup(u => u.FindByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _hasher.Setup(h => h.Verify(user.PasswordHash, "secret"))
            .Returns(true);
        _hasher.Setup(h => h.Hash("brand-new")).Returns("new-hash");

        _users.Setup(u => u.UpdateAsync(user, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        await _sut.ChangePasswordAsync(user.Id, new PasswordChange("secret", "brand-new"), CancellationToken.None);

        _sessions.Verify(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LogoutAsync_KnownToken_DeletesSession()
    {
        _sessions.Setup(s => s.DeleteAsync(AuthService.HashToken("tok"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await _sut.LogoutAsync("tok", CancellationToken.None);

        _sessions.Verify(s => s.DeleteAsync(AuthService.HashToken("tok"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LogoutAsync_UnknownToken_DoesNothing()
    {
        _sessions.Setup(s => s.DeleteAsync(AuthService.HashToken("tok"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await _sut.LogoutAsync("tok", CancellationToken.None);

        _sessions.Verify(s => s.DeleteAsync(AuthService.HashToken("tok"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void HashToken_KnownInput_ReturnsLowerHexSha256()
    {
        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            AuthService.HashToken("abc"));
    }

    private static User BuildUser(bool mustChange = false, Role role = Role.Viewer) =>
        User.Register("alice", "old-hash", role, mustChange, Now);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
