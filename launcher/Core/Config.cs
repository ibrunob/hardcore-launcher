using System.IO;

class Config
{
    public string mode = "host";
    public string address = "";
    public string embedded = "";
    public string friends = "";
    public int port = 25565;
    public string shared = "";      // última dirección enviada a los amigos
    public string hostAddress = ""; // dirección con la que se entra a este servidor
    public string p2p = "";         // clave cifrada de la conexión directa; de ella sale la dirección
    public string account = "";    // nombre de la última cuenta Microsoft, solo para rellenar el nombre
    public string uuid = "";       // identificador real de la cuenta antigua, para conservar sus datos
    public string offlineName = ""; // nombre con el que se juega
    public bool guide;             // ya ha visto los primeros pasos
    public string backup = "";    // «yes» si este PC puede seguir la partida de un amigo; vacío si no se ha preguntado
    public string party = "", partyAddress = ""; // la última partida ajena y la dirección con la que se entró
    public string version = "";   // Minecraft para alojar; vacío es siempre la última
    public bool eula;
    public bool sodium = true;     // abrir el juego con Sodium
    public bool fullbright = true; // abrir el juego con Fullbright
    public bool autoReset = true;  // empezar otro mundo cuando muere alguien

    static string FilePath { get { return Path.Combine(Paths.Dir(), "config.json"); } }

    public static Config Load()
    {
        var c = Disk.Load(FilePath, t => Json.Convert<Config>(Json.Parse(t))) ?? new Config();
        // Un «null» escrito a mano no debe tirar el launcher.
        foreach (var f in typeof(Config).GetFields()) if (f.FieldType == typeof(string) && f.GetValue(c) == null) f.SetValue(c, "");
        if (c.port < 1 || c.port > 65535) c.port = 25565;
        return c;
    }
    public void Save() { Disk.Save(FilePath, Json.Write(this)); }
}
