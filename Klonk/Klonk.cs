using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.IoC;
using System;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using System.Net.Sockets;
using System.Text;
using Dalamud.Game.ClientState.Conditions;

namespace Klonk
{
    public class Klonk : IDalamudPlugin
    {
        public string Name => "Klonk";
        private const string CommandName = "/klonk";

        private Configuration Configuration { get; init; }
        private KlonkUI UI { get; init; }
        private UdpClient udpClient;

        private bool isConnected = false;
        private string lastKnownClockString = string.Empty;
        private string clockString = string.Empty;
        private string lastPoppedDuty = string.Empty;
        private double timeSinceLastKeepalive = 0;
        private double timeSinceLastSendString = 0;

        // Reported by PhalanxTray in reply to HELLO/KEEPALIVE. The tray knows the
        // attached hardware, so it decides what the display can fit; we only need
        // to know whether it can render text at all.
        private bool displaySupportsText = true;

        public Klonk(IDalamudPluginInterface pluginInterface)
        {
            DalamudContainer.Initialize(pluginInterface);
            udpClient = new UdpClient();
            udpClient.Client.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));

            this.Configuration = DalamudContainer.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
            this.Configuration.Initialize(DalamudContainer.PluginInterface);

            this.UI = new KlonkUI(this.Configuration);

            DalamudContainer.CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
            {
                HelpMessage = "Toggles klonk activity"
            });

            DalamudContainer.PluginInterface.UiBuilder.Draw += DrawUI;
            DalamudContainer.PluginInterface.UiBuilder.OpenConfigUi += DrawConfigUI;

            DalamudContainer.Framework.Update += OnUpdate;
            DalamudContainer.ClientState.Login += OnLogin;
            DalamudContainer.ClientState.Logout += OnLogout;
            DalamudContainer.ClientState.CfPop += OnDutyFound;

            if (DalamudContainer.ClientState.IsLoggedIn)
                ActivateKlonk();
        }

        public void Dispose()
        {
            DalamudContainer.PluginInterface.UiBuilder.Draw -= DrawUI;
            DalamudContainer.PluginInterface.UiBuilder.OpenConfigUi -= DrawConfigUI;
            DalamudContainer.Framework.Update -= OnUpdate;
            DalamudContainer.ClientState.Login -= OnLogin;
            DalamudContainer.ClientState.Logout -= OnLogout;
            DalamudContainer.ClientState.CfPop -= OnDutyFound;

            UI.Dispose();
            DeactivateKlonk();
            DalamudContainer.CommandManager.RemoveHandler(CommandName);
        }

        private void OnCommand(string command, string args)
        {
            if (!isConnected)
                ActivateKlonk();
            else
                DeactivateKlonk();
        }

        private void Send(string message)
        {
            Byte[] data = Encoding.ASCII.GetBytes(message);
            try
            {
                udpClient.Send(data, data.Length, "127.0.0.1", 11001);
            }
            catch (Exception e)
            {
                DalamudContainer.ChatGui.PrintError(e.ToString());
            }
        }

        // PhalanxTray answers HELLO/KEEPALIVE with CAPS|ContentModeId|Tubes|Text.
        private void PollCapabilities()
        {
            while (udpClient.Available > 0)
            {
                try
                {
                    var remote = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                    string response = Encoding.ASCII.GetString(udpClient.Receive(ref remote));
                    var parts = response.Split('|');
                    if (parts.Length >= 4 && parts[0] == "CAPS" && parts[1] == "FinalFantasyXIV")
                        displaySupportsText = parts[3] == "1";
                }
                catch (Exception e)
                {
                    DalamudContainer.ChatGui.PrintError(e.ToString());
                    return;
                }
            }
        }

        private void OnUpdate(IFramework framework)
        {
            if (!isConnected)
                return;

            PollCapabilities();

            if (timeSinceLastKeepalive >= 1000)
            {
                Send("KEEPALIVE|FinalFantasyXIV");
                timeSinceLastKeepalive = 0;
            }
            timeSinceLastKeepalive += framework.UpdateDelta.TotalMilliseconds;

            GenerateClockString();

            // To not spam the device, only send an update when the text differs.
            if (!clockString.Equals(lastKnownClockString) || timeSinceLastSendString >= 1000)
            {
                lastKnownClockString = clockString;
                Send("SENDDATA|FinalFantasyXIV|" + clockString);
                timeSinceLastSendString = 0;
            }
            timeSinceLastSendString += framework.UpdateDelta.TotalMilliseconds;
        }

        private void OnLogin()
        {
            ActivateKlonk();
        }

        private void OnLogout(int type, int code)
        {
            DeactivateKlonk();
        }

        private void OnDutyFound(ContentFinderCondition condition)
        {
            lastPoppedDuty = condition.Name.ToString();
        }

        private void DrawUI()
        {
            this.UI.Draw();
        }

        private void DrawConfigUI()
        {
            this.UI.SettingsVisible = true;
        }

        private void ActivateKlonk()
        {
            if (isConnected)
                return;

            Send("HELLO|FinalFantasyXIV");
            isConnected = true;
        }

        private void DeactivateKlonk()
        {
            if (!isConnected)
                return;

            DalamudContainer.ChatGui.Print("Disconnected from klonk.");
            Send("GOODBYE|FinalFantasyXIV");

            lastKnownClockString = string.Empty;
            clockString = string.Empty;
            isConnected = false;
        }

        private void GenerateClockString()
        {
            if (DalamudContainer.Condition[ConditionFlag.WaitingForDutyFinder] && !DalamudContainer.Condition[ConditionFlag.WaitingForDuty])
            {
                clockString = $"Wildcard|{lastPoppedDuty} is Ready";
                return;
            }

            // Separate events based on whether we're in combat or not.
            IPlayerCharacter? localPlayer = DalamudContainer.ObjectTable.LocalPlayer;
            if (localPlayer == null)
                return;

            // Send raw content; PhalanxTray folds it to ASCII and fits it to the
            // display, since it knows the attached model. Show HP and cast timers
            // when the weapon is drawn or in combat; otherwise the clock (or a
            // target name) takes over.
            IGameObject? currentTarget = DalamudContainer.TargetManager.FocusTarget != null ? DalamudContainer.TargetManager.FocusTarget : DalamudContainer.TargetManager.Target;
            const StatusFlags engagedFlags = StatusFlags.InCombat | StatusFlags.WeaponOut;
            if ((localPlayer.StatusFlags & engagedFlags) != 0)
            {
                if (localPlayer.TargetObject != null && currentTarget != null && currentTarget.ObjectKind == ObjectKind.BattleNpc)
                {
                    if (currentTarget is not IBattleChara bc)
                    {
                        DalamudContainer.ChatGui.PrintError("OnUpdate: Could not cast currentTarget to IBattleChara!");
                        DeactivateKlonk();
                        return;
                    }

                    if (bc.IsCasting)
                        clockString = $"Wildcard|{(bc.TotalCastTime - bc.CurrentCastTime).ToString("0.00")}";
                    else
                        clockString = $"Wildcard|{localPlayer.CurrentHp}";
                }
                else
                    clockString = $"Wildcard|{localPlayer.CurrentHp}";
            }
            else if (displaySupportsText && currentTarget != null)
            {
                clockString = $"Wildcard|{currentTarget.Name.TextValue}";
            }
            else
            {
                // Nothing to show out of combat: let the tray draw its clock.
                clockString = "Time";
            }
        }
    }
}
