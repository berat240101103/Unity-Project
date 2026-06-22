
public static class GameModeData
{
    public enum Mode { Local, Online }

    public static Mode SelectedMode { get; set; } = Mode.Local;

    public static string PendingLobbyNotice = "";
    public static int MyOnlineSeat { get; set; } = 1;
    public static int PlayerCount { get; set; } = 2;
}