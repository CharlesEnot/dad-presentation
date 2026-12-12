using HarvestLink.Core.Models;

namespace HarvestLink.Desktop.Services;

/// <summary>Holds the signed-in participant. Authentication is out of scope (see README).</summary>
public class UserSession
{
    public User? Current { get; private set; }
    public event Action? Changed;

    public void Set(User? user)
    {
        Current = user;
        Changed?.Invoke();
    }
}
