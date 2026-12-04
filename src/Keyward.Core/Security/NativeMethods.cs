using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Keyward.Core.Security;

/// <summary>P/Invoke surface used to validate Windows account credentials.</summary>
internal static class NativeMethods
{
    /// <summary>Validates credentials without granting an interactive session.</summary>
    internal const int Logon32LogonNetwork = 3;

    internal const int Logon32ProviderDefault = 0;

    internal const int ErrorLogonFailure = 1326;
    internal const int ErrorAccountRestriction = 1327;
    internal const int ErrorInvalidLogonHours = 1328;
    internal const int ErrorInvalidWorkstation = 1329;
    internal const int ErrorPasswordExpired = 1330;
    internal const int ErrorAccountDisabled = 1331;
    internal const int ErrorLogonTypeNotGranted = 1385;
    internal const int ErrorPasswordMustChange = 1907;
    internal const int ErrorAccountLockedOut = 1909;

    /// <summary>UF_PASSWD_NOTREQD: the account signs in without a password.</summary>
    internal const int UserFlagPasswordNotRequired = 0x0020;

    internal const int NerrSuccess = 0;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "LogonUserW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool LogonUser(
        string lpszUsername,
        string? lpszDomain,
        IntPtr lpszPassword,
        int dwLogonType,
        int dwLogonProvider,
        out SafeAccessTokenHandle phToken);

    /// <summary>
    /// Reads account flags from the local SAM. Read-only: unlike a failed logon it
    /// does not touch the bad-password counter and cannot lock the account out.
    /// </summary>
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "NetUserGetInfo")]
    internal static extern int NetUserGetInfo(
        string? serverName,
        string userName,
        int level,
        out IntPtr buffer);

    [DllImport("netapi32.dll", EntryPoint = "NetApiBufferFree")]
    internal static extern int NetApiBufferFree(IntPtr buffer);

    /// <summary>Level 1 account information returned by <see cref="NetUserGetInfo"/>.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct UserInfo1
    {
        internal IntPtr Name;
        internal IntPtr Password;
        internal uint PasswordAge;
        internal uint Privilege;
        internal IntPtr HomeDirectory;
        internal IntPtr Comment;
        internal uint Flags;
        internal IntPtr ScriptPath;
    }
}
