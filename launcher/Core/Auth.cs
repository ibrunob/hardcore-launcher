using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

class Session { public string Name, Uuid, Token, Xuid = ""; public bool Offline; }

/// Identidad local: sin conexión con Microsoft, el nombre lo elige el jugador.
static class Auth
{
    public static bool ValidName(string n) { return Regex.IsMatch(n ?? "", @"\A[A-Za-z0-9_]{3,16}\z"); }

    public static Session Offline(string name)
    {
        return new Session { Name = name, Uuid = OfflineUuid(name).Replace("-", ""), Token = "0", Offline = true };
    }

    /// El mismo UUID que asigna un servidor sin verificación (UUID.nameUUIDFromBytes de Java).
    public static string OfflineUuid(string name)
    {
        byte[] h;
        using (var md5 = MD5.Create()) h = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
        h[6] = (byte)(h[6] & 0x0f | 0x30);
        h[8] = (byte)(h[8] & 0x3f | 0x80);
        return new Guid(BitConverter.ToString(h).Replace("-", "")).ToString();
    }

    // Cifrado con la cuenta de Windows: el archivo no sirve en otro PC.
    public static string Protect(string s)
    {
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser));
    }
    public static string Unprotect(string s)
    {
        try { return string.IsNullOrEmpty(s) ? null : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser)); }
        catch { return null; }
    }
}
