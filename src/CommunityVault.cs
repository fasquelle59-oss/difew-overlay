using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Vigie;

internal static class CommunityVault
{
    private const int NoPrompt = 1;
    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Length; public nint Pointer; }

    [DllImport("Crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(in Blob input, nint description, nint entropy,
        nint reserved, nint prompt, int flags, out Blob output);

    [DllImport("Crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(in Blob input, nint description, nint entropy,
        nint reserved, nint prompt, int flags, out Blob output);

    [DllImport("Kernel32.dll")]
    private static extern nint LocalFree(nint memory);

    public static string Protect(string token)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(token);
        try { return Convert.ToBase64String(Transform(bytes, protect: true)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public static string Unprotect(string encrypted)
    {
        byte[] bytes = Transform(Convert.FromBase64String(encrypted), protect: false);
        try { return Encoding.ASCII.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static byte[] Transform(byte[] bytes, bool protect)
    {
        if (bytes.Length is 0 or > 4096) throw new FormatException("Identité communautaire illisible.");
        nint memory = Marshal.AllocHGlobal(bytes.Length);
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            var input = new Blob { Length = bytes.Length, Pointer = memory };
            bool success = protect
                ? CryptProtectData(in input, 0, 0, 0, 0, NoPrompt, out output)
                : CryptUnprotectData(in input, 0, 0, 0, 0, NoPrompt, out output);
            if (!success) throw new Win32Exception(Marshal.GetLastWin32Error(), "Le coffre Windows ne peut pas ouvrir l’identité communautaire.");
            var result = new byte[output.Length];
            Marshal.Copy(output.Pointer, result, 0, result.Length);
            return result;
        }
        finally
        {
            if (protect) Marshal.Copy(new byte[bytes.Length], 0, memory, bytes.Length);
            Marshal.FreeHGlobal(memory);
            if (output.Pointer != 0)
            {
                if (!protect) Marshal.Copy(new byte[output.Length], 0, output.Pointer, output.Length);
                _ = LocalFree(output.Pointer);
            }
        }
    }
}
