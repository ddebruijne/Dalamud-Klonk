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

        public Klonk(IDalamudPluginInterface pluginInterface)
        {
            DalamudContainer.Initialize(pluginInterface);
            udpClient = new UdpClient();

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

        private string GetPaddedHP(IPlayerCharacter p)
        {
            return p.CurrentHp.ToString().PadLeft(Configuration.AmountTubes, '0');
        }

        private void OnUpdate(IFramework framework)
        {
            if (!isConnected)
                return;

            if (timeSinceLastKeepalive >= 1000)
            {
                Byte[] hello = Encoding.ASCII.GetBytes("KEEPALIVE|FinalFantasyXIV");
                try
                {
                    udpClient.Send(hello, hello.Length, "127.0.0.1", 11001);
                }
                catch (Exception e)
                {
                    DalamudContainer.ChatGui.PrintError(e.ToString());
                }

                timeSinceLastKeepalive = 0;
            }
            timeSinceLastKeepalive += framework.UpdateDelta.TotalMilliseconds;

            GenerateClockString();

            // To not spam the device, only send an update when the text differs.
            if (!clockString.Equals(lastKnownClockString) || timeSinceLastSendString >= 1000)
            {
                lastKnownClockString = clockString;

                String s = "SENDDATA|FinalFantasyXIV|" + clockString;
                Byte[] senddata = Encoding.ASCII.GetBytes(s);
                try
                {
                    udpClient.Send(senddata, senddata.Length, "127.0.0.1", 11001);
                    Console.WriteLine(s);
                }
                catch (Exception e)
                {
                    DalamudContainer.ChatGui.PrintError(e.ToString());
                }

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

            Byte[] hello = Encoding.ASCII.GetBytes("HELLO|FinalFantasyXIV");
            try
            {
                udpClient.Send(hello, hello.Length, "127.0.0.1", 11001);
            }
            catch (Exception e)
            {
                DalamudContainer.ChatGui.PrintError(e.ToString());
            }

            isConnected = true;
        }

        private void DeactivateKlonk()
        {
            if (!isConnected)
                return;

            DalamudContainer.ChatGui.Print("Disconnected from klonk.");
            Byte[] hello = Encoding.ASCII.GetBytes("GOODBYE|FinalFantasyXIV");
            try
            {
                udpClient.Send(hello, hello.Length, "127.0.0.1", 11001);
            }
            catch (Exception e)
            {
                DalamudContainer.ChatGui.PrintError(e.ToString());
            }

            lastKnownClockString = string.Empty;
            clockString = string.Empty;
            isConnected = false;
        }

        private void GenerateClockString()
        {
            if (DalamudContainer.Condition[ConditionFlag.WaitingForDutyFinder] && !DalamudContainer.Condition[ConditionFlag.WaitingForDuty])
            {
                clockString = $"{lastPoppedDuty} is Ready";
                return;
            }

            // Separate events based on whether we're in combat or not.
            IPlayerCharacter? localPlayer = DalamudContainer.ObjectTable.LocalPlayer;
            if (localPlayer == null)
                return;

            IGameObject? currentTarget = DalamudContainer.TargetManager.FocusTarget != null ? DalamudContainer.TargetManager.FocusTarget : DalamudContainer.TargetManager.Target;
            if ((localPlayer.StatusFlags & StatusFlags.InCombat) != 0)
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
                        clockString = (bc.TotalCastTime - bc.CurrentCastTime).ToString("0.00");
                    else
                        clockString = GetPaddedHP(localPlayer);
                }
                else
                    clockString = GetPaddedHP(localPlayer);
            }
            else
            {
                if (Configuration.SupportsText && currentTarget != null)
                    clockString = currentTarget.Name.TextValue;
                else
                    clockString = GetPaddedHP(localPlayer);
            }
        }
    }
}
