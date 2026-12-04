using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Keyward.Core.Abstractions;
using Microsoft.Win32.SafeHandles;

namespace Keyward.Core.Security;

/// <summary>
/// Validates the supplied password against the interactive Windows account by
/// requesting a network logon token, which authenticates without creating a session.
/// The password is copied to unmanaged memory and zeroed immediately afterwards.
/// </summary>
public sealed class WindowsCredentialValidator : IWindowsCredentialValidator
{
    private readonly Lazy<WindowsIdentity> identity = new(WindowsIdentity.GetCurrent);
    private readonly Lazy<bool> blankPassword;

    public WindowsCredentialValidator() => blankPassword = new Lazy<bool>(ProbeBlankPassword);

    public string CurrentDomain => Environment.UserDomainName;

    public string CurrentUserName => Environment.UserName;

    public string CurrentUserSid =>
        identity.Value.User?.Value ?? throw new InvalidOperationException("The current identity has no SID.");

    public bool HasBlankPassword() => blankPassword.Value;

    public CredentialValidationResult Validate(ReadOnlySpan<char> password)
    {
        if (password.IsEmpty)
        {
            // A network logon always rejects blank passwords, so fail fast with a clear reason.
            return CredentialValidationResult.InvalidPassword;
        }

        IntPtr passwordPointer = IntPtr.Zero;
        SafeAccessTokenHandle? token = null;

        try
        {
            passwordPointer = CopyToUnmanaged(password);

            bool success = NativeMethods.LogonUser(
                CurrentUserName,
                CurrentDomain,
                passwordPointer,
                NativeMethods.Logon32LogonNetwork,
                NativeMethods.Logon32ProviderDefault,
                out token);

            return success ? CredentialValidationResult.Valid : MapError(Marshal.GetLastWin32Error());
        }
        finally
        {
            token?.Dispose();

            if (passwordPointer != IntPtr.Zero)
            {
                ZeroAndFree(passwordPointer, password.Length);
            }
        }
    }

    private static CredentialValidationResult MapError(int error) => error switch
    {
        NativeMethods.ErrorLogonFailure => CredentialValidationResult.InvalidPassword,
        NativeMethods.ErrorAccountRestriction => CredentialValidationResult.AccountUnavailable,
        NativeMethods.ErrorInvalidLogonHours => CredentialValidationResult.AccountUnavailable,
        NativeMethods.ErrorInvalidWorkstation => CredentialValidationResult.AccountUnavailable,
        NativeMethods.ErrorPasswordExpired => CredentialValidationResult.AccountUnavailable,
        NativeMethods.ErrorPasswordMustChange => CredentialValidationResult.AccountUnavailable,
        NativeMethods.ErrorAccountDisabled => CredentialValidationResult.AccountUnavailable,
        NativeMethods.ErrorAccountLockedOut => CredentialValidationResult.AccountUnavailable,
        NativeMethods.ErrorLogonTypeNotGranted => CredentialValidationResult.Unsupported,
        _ => CredentialValidationResult.InvalidPassword,
    };

    /// <summary>
    /// Reads the account flags from the local SAM. This is a read-only query on
    /// purpose: probing with an empty password would count as a failed logon and
    /// could lock the account out. When the account is not local the query fails and
    /// the safe answer is that a password exists.
    /// </summary>
    private bool ProbeBlankPassword()
    {
        IntPtr buffer = IntPtr.Zero;

        try
        {
            if (NativeMethods.NetUserGetInfo(null, CurrentUserName, 1, out buffer)
                != NativeMethods.NerrSuccess)
            {
                return false;
            }

            var info = Marshal.PtrToStructure<NativeMethods.UserInfo1>(buffer);
            return (info.Flags & NativeMethods.UserFlagPasswordNotRequired) != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                int freeResult = NativeMethods.NetApiBufferFree(buffer);
                Debug.Assert(freeResult == NativeMethods.NerrSuccess, "NetApiBufferFree failed.");
            }
        }
    }

    private static IntPtr CopyToUnmanaged(ReadOnlySpan<char> value)
    {
        // Null terminated UTF-16 buffer expected by LogonUserW.
        IntPtr pointer = Marshal.AllocHGlobal((value.Length + 1) * sizeof(char));

        unsafe
        {
            var destination = new Span<char>((void*)pointer, value.Length + 1);
            value.CopyTo(destination);
            destination[value.Length] = '\0';
        }

        return pointer;
    }

    private static void ZeroAndFree(IntPtr pointer, int charCount)
    {
        unsafe
        {
            new Span<char>((void*)pointer, charCount + 1).Clear();
        }

        Marshal.FreeHGlobal(pointer);
    }
}
