using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarvestLink.Core.Data;
using HarvestLink.Core.Models;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Desktop.ViewModels;

public partial class AuthViewModel : ObservableObject
{
    private readonly IUserService _userService;
    private readonly UserSession _session;
    private readonly IDbContextFactory<HarvestLinkDbContext> _dbFactory;
    private readonly DispatcherTimer _pollTimer;
    private int? _pendingUserId;

    public event EventHandler<AuthSuccessEventArgs>? AuthenticationSucceeded;

    [ObservableProperty] private string _screen = "Login"; // "Login", "Register", or "Pending"
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _confirmPassword = "";
    [ObservableProperty] private string _fullName = "";
    [ObservableProperty] private string _businessName = "";
    [ObservableProperty] private string _location = "";
    [ObservableProperty] private UserRole _selectedRole = UserRole.Grower;
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private bool _isLoading;

    [ObservableProperty] private string _pendingAccountEmail = "";
    [ObservableProperty] private string _pendingAccountDetails = "";
    [ObservableProperty] private string _pendingHeadline = "Getting Verified...";
    [ObservableProperty] private string _pendingMessage = "";
    [ObservableProperty] private bool _isPendingUnverified;

    public ObservableCollection<UserRole> AvailableRoles { get; } = new()
    {
        UserRole.Grower,
        UserRole.Buyer
    };

    public AuthViewModel(IUserService userService, UserSession session, IDbContextFactory<HarvestLinkDbContext> dbFactory)
    {
        _userService = userService;
        _session = session;
        _dbFactory = dbFactory;
        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _pollTimer.Tick += async (_, _) => await CheckVerificationStatusAsync();
    }

    [RelayCommand]
    public void SwitchToRegister()
    {
        StopPolling();
        ErrorMessage = "";
        Screen = "Register";
    }

    [RelayCommand]
    public void SwitchToLogin()
    {
        StopPolling();
        _pendingUserId = null;
        ErrorMessage = "";
        Screen = "Login";
    }

    [RelayCommand]
    public async Task LoginAsync()
    {
        try
        {
            ErrorMessage = "";
            IsLoading = true;

            if (string.IsNullOrWhiteSpace(Email))
            {
                ErrorMessage = "Please enter email";
                return;
            }

            if (string.IsNullOrWhiteSpace(Password))
            {
                ErrorMessage = "Please enter password";
                return;
            }

            var allUsers = await _userService.GetAllAsync();
            var user = allUsers.FirstOrDefault(u => u.Name.Equals(Email.Trim(), StringComparison.OrdinalIgnoreCase));

            if (user == null)
            {
                ErrorMessage = "Account not found";
                return;
            }

            if (string.IsNullOrEmpty(user.PasswordHash))
            {
                ErrorMessage = user.Role == UserRole.Verifier
                    ? "Use the 'Sign in as Verifier' button below."
                    : "This seeded account does not have a password configured.";
                return;
            }

            if (!PasswordHasher.VerifyPassword(Password, user.PasswordHash))
            {
                ErrorMessage = "Incorrect password";
                return;
            }

            if (!user.IsVerified)
            {
                EnterPendingScreen(user);
                return;
            }

            CompleteAuth(user);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Login failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task LoginAsVerifierAsync()
    {
        try
        {
            ErrorMessage = "";
            IsLoading = true;
            var allUsers = await _userService.GetAllAsync();
            var verifier = allUsers.FirstOrDefault(u => u.Role == UserRole.Verifier);
            if (verifier == null)
            {
                ErrorMessage = "Verifier account not found in database.";
                return;
            }

            CompleteAuth(verifier);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Verifier sign-in failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task RegisterAsync()
    {
        try
        {
            ErrorMessage = "";
            IsLoading = true;

            if (string.IsNullOrWhiteSpace(Email))
            {
                ErrorMessage = "Email is required";
                return;
            }

            if (string.IsNullOrWhiteSpace(FullName))
            {
                ErrorMessage = "Full name is required";
                return;
            }

            if (string.IsNullOrWhiteSpace(Password) || Password.Length < 6)
            {
                ErrorMessage = "Password must be at least 6 characters";
                return;
            }

            if (Password != ConfirmPassword)
            {
                ErrorMessage = "Passwords do not match";
                return;
            }

            var emailTrimmed = Email.Trim();
            var allUsers = await _userService.GetAllAsync();
            if (allUsers.Any(u => u.Name.Equals(emailTrimmed, StringComparison.OrdinalIgnoreCase)))
            {
                ErrorMessage = "Email already registered";
                return;
            }

            var newUser = new User
            {
                Name = emailTrimmed,
                PasswordHash = PasswordHasher.HashPassword(Password),
                Role = SelectedRole,
                BusinessName = BusinessName.Trim(),
                Location = Location.Trim(),
                IsVerified = false,
                VerificationStatus = AccountVerificationStatus.Pending
            };

            await using var db = await _dbFactory.CreateDbContextAsync();
            db.Users.Add(newUser);
            await db.SaveChangesAsync();

            EnterPendingScreen(newUser);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Registration failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task CheckVerificationStatusAsync()
    {
        if (_pendingUserId == null || Screen != "Pending")
            return;

        try
        {
            var latest = await _userService.GetByIdAsync(_pendingUserId.Value);
            if (latest == null)
                return;

            if (latest.IsVerified && latest.VerificationStatus == AccountVerificationStatus.Verified)
            {
                StopPolling();
                CompleteAuth(latest);
                return;
            }

            UpdatePendingDisplay(latest);
        }
        catch
        {
            // Keep waiting on transient read error
        }
    }

    private void EnterPendingScreen(User user)
    {
        _pendingUserId = user.Id;
        PendingAccountEmail = user.Name;
        var business = string.IsNullOrWhiteSpace(user.BusinessName) ? "(none)" : user.BusinessName;
        var location = string.IsNullOrWhiteSpace(user.Location) ? "(none)" : user.Location;
        PendingAccountDetails = $"Role: {user.Role}\nBusiness: {business}\nLocation: {location}";
        UpdatePendingDisplay(user);
        ErrorMessage = "";
        Screen = "Pending";
        _pollTimer.Start();
    }

    private void UpdatePendingDisplay(User user)
    {
        if (user.VerificationStatus == AccountVerificationStatus.Unverified)
        {
            IsPendingUnverified = true;
            PendingHeadline = "Account Marked Unverified";
            PendingMessage = "The reviewer marked your account as unverified. You cannot access HarvestLink unless a verified member approves your account.";
        }
        else
        {
            IsPendingUnverified = false;
            PendingHeadline = "Getting Verified...";
            PendingMessage = "Your account has been created and is waiting to be verified by the reviewer on the other end. This screen updates automatically once they verify or unverify you.";
        }
    }

    private void StopPolling() => _pollTimer.Stop();

    private void CompleteAuth(User user)
    {
        StopPolling();
        _pendingUserId = null;
        _session.Set(user);
        ClearFields();
        AuthenticationSucceeded?.Invoke(this, new AuthSuccessEventArgs { User = user });
    }

    private void ClearFields()
    {
        Email = "";
        Password = "";
        ConfirmPassword = "";
        FullName = "";
        BusinessName = "";
        Location = "";
        SelectedRole = UserRole.Grower;
        ErrorMessage = "";
        Screen = "Login";
    }
}

public class AuthSuccessEventArgs : EventArgs
{
    public User? User { get; set; }
}
