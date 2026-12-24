using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

/// Abre el puerto en el router (UPnP) y en el firewall de Windows.
class Router
{
    string control, service;
    public string LocalIp;

    public static string PublicIp()
    {
        foreach (string u in new[] { "https://api.ipify.org", "https://checkip.amazonaws.com" })
            try { IPAddress a; string s = Net.Get(u).Trim(); if (IPAddress.TryParse(s, out a)) return s; } catch { }
        return null;
    }

    static string FindLocalIp()
    {
        using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
        {
            s.Connect("1.1.1.1", 53); // UDP: no envía nada, solo elige la tarjeta de red
            return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
        }
    }

    public static Router Find()
    {
        var r = new Router { LocalIp = FindLocalIp() };
        try
        {
            using (var u = new UdpClient(new IPEndPoint(IPAddress.Parse(r.LocalIp), 0)))
            {
                u.Client.ReceiveTimeout = 1500;
                var to = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                foreach (string st in new[] { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2", "upnp:rootdevice" })
                {
                    byte[] m = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: " + st + "\r\n\r\n");
                    u.Send(m, m.Length, to); u.Send(m, m.Length, to);
                }
                DateTime end = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < end && r.control == null)
                {
                    IPEndPoint from = null;
                    string resp = Encoding.ASCII.GetString(u.Receive(ref from));
                    var loc = Regex.Match(resp, @"^location:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                    if (loc.Success) try { r.ReadDescription(loc.Groups[1].Value); } catch { }
                }
            }
        }
        catch (SocketException) { }
        return r;
    }

    void ReadDescription(string url)
    {
        string xml = Net.Get(url);
        foreach (Match m in Regex.Matches(xml, "<service>(.*?)</service>", RegexOptions.Singleline))
        {
            var t = Regex.Match(m.Value, @"<serviceType>\s*(urn:schemas-upnp-org:service:WAN(?:IP|PPP)Connection:\d)\s*<");
            var c = Regex.Match(m.Value, @"<controlURL>\s*(.*?)\s*<");
            if (!t.Success || !c.Success) continue;
            service = t.Groups[1].Value;
            control = new Uri(new Uri(url), c.Groups[1].Value).ToString();
            return;
        }
    }

    public bool Found { get { return control != null; } }

    Response Soap(string action, string body)
    {
        return Net.Send("POST", control,
            "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:"
            + action + " xmlns:u=\"" + service + "\">" + body + "</u:" + action + "></s:Body></s:Envelope>",
            "text/xml; charset=\"utf-8\"", null, "\"" + service + "#" + action + "\"");
    }

    public string ExternalIp()
    {
        try { var m = Regex.Match(Soap("GetExternalIPAddress", "").Body, @"<NewExternalIPAddress>\s*([\d.]+)"); return m.Success ? m.Groups[1].Value : null; }
        catch { return null; }
    }

    /// Null si se abrió; si no, el motivo.
    public string Open(int port)
    {
        try
        {
            var r = Soap("AddPortMapping", "<NewRemoteHost></NewRemoteHost><NewExternalPort>" + port + "</NewExternalPort><NewProtocol>TCP</NewProtocol><NewInternalPort>"
                + port + "</NewInternalPort><NewInternalClient>" + LocalIp + "</NewInternalClient><NewEnabled>1</NewEnabled><NewPortMappingDescription>Minecraft Hardcore</NewPortMappingDescription><NewLeaseDuration>0</NewLeaseDuration>");
            if (r.Status == 200) return null;
            var m = Regex.Match(r.Body, @"<errorCode>(\d+)");
            return m.Success ? (m.Groups[1].Value == "718" ? "otro equipo ya usa ese puerto" : "error " + m.Groups[1].Value) : "error " + r.Status;
        }
        catch (Exception e) { return e.Message; }
    }

    public void Close(int port)
    {
        try { Soap("DeletePortMapping", "<NewRemoteHost></NewRemoteHost><NewExternalPort>" + port + "</NewExternalPort><NewProtocol>TCP</NewProtocol>"); } catch { }
    }

    static int Netsh(string args, bool admin)
    {
        var psi = new ProcessStartInfo("netsh", args) { UseShellExecute = admin, WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true };
        if (admin) psi.Verb = "runas";
        else psi.RedirectStandardOutput = true;
        using (var p = Process.Start(psi))
        {
            if (!admin) p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    static string Rule(int port) { return "name=\"Hardcore Launcher " + port + "\""; }
    public static bool FirewallOpen(int port) { return Netsh("advfirewall firewall show rule " + Rule(port), false) == 0; }

    /// Pide permiso de administrador una única vez. False si se rechaza.
    public static bool OpenFirewall(int port)
    {
        try { return Netsh("advfirewall firewall add rule " + Rule(port) + " dir=in action=allow protocol=TCP localport=" + port, true) == 0; }
        catch (Win32Exception) { return false; }
    }
}
