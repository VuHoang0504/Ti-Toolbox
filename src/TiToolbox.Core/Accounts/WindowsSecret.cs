using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace TiToolbox.Core.Accounts;

/// <summary>Encrypts a text so that only this Windows account on this PC can read it.</summary>
internal static class WindowsSecret
{
    public static string Protect(string text) => Convert.ToBase64String(Run(System.Text.Encoding.UTF8.GetBytes(text), protect: true));

    public static string Unprotect(string secret) => System.Text.Encoding.UTF8.GetString(Run(Convert.FromBase64String(secret), protect: false));

    private static byte[] Run(byte[] input, bool protect)
    {
        const uint noPrompts = 1;
        GCHandle pin = GCHandle.Alloc(input, GCHandleType.Pinned);
        try
        {
            Blob source = new() { Size = input.Length, Data = pin.AddrOfPinnedObject() };
            bool done = protect
                ? CryptProtectData(ref source, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noPrompts, out Blob result)
                : CryptUnprotectData(ref source, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noPrompts, out result);
            if (!done) throw new CryptographicException(new Win32Exception().Message);
            byte[] output = new byte[result.Size];
            Marshal.Copy(result.Data, output, 0, output.Length);
            _ = LocalFree(result.Data);
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
            pin.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
