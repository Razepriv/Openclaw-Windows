namespace OpenClaw.Tray.Services;

/// <summary>
/// Phase 11 contract for registering OpenClaw to launch at sign-in.
/// The concrete implementation writes to HKCU Run; unit tests use an
/// in-memory fake.
/// </summary>
public interface IAutoStartManager
{
    bool IsEnabled();
    void Enable();
    void Disable();
}
