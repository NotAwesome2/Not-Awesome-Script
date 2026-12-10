//pluginref __item.dll
//pluginref _extralevelprops.dll
//pluginref _na2lib.dll

//reference System.Core.dll
//reference System.dll


using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Linq;
using System.Text;
using MCGalaxy;
using MCGalaxy.Maths;
using MCGalaxy.Events.PlayerEvents;
using MCGalaxy.Events.LevelEvents;
using MCGalaxy.Events.PlayerDBEvents;
using MCGalaxy.Commands;
using MCGalaxy.Network;
using MCGalaxy.Blocks.Extended;
using BlockID = System.UInt16;
using ExtraLevelProps;
using NA2;
using System.Globalization;
using MCGalaxy.Tasks;
using System.Diagnostics;
using System.Text.RegularExpressions;

//COLLAPSE EVERYTHING IN VS WITH CTRL M A
namespace PluginCCS {

    public class CmdDefineHotkey : Command2 {
        public override string name { get { return "DefineHotkey"; } }
        public override string shortcut { get { return ""; } }
        public override bool MessageBlockRestricted { get { return true; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }
        public override bool LogUsage { get { return true; } }
        public override CommandPerm[] ExtraPerms {
            get { return new[] { new CommandPerm(LevelPermission.Operator, "can run DefineHotkey without message blocks") }; }
        }

        public override void Use(Player p, string message, CommandData data) {
            if (!(data.Context == CommandContext.MessageBlock || CheckExtraPerm(p, data, 1))) { return; }
            string[] args = message.SplitSpaces(3);
            if (args.Length != 3) { p.Message("&WNot enough args to define hotkey."); Help(p); return; }

            int keycode = Hotkeys.GetKeyCode(p, args[1]);
            if (keycode == 0) { return; }

            string fullAction = args[2] + "◙";
            if (fullAction.Length > NetUtils.StringSize) {
                p.Message("Hotkey text is too long ({0}), must be {1} at most.", fullAction.Length, NetUtils.StringSize);
                return;
            }
            Hotkeys.DefineFor(p, args[0], fullAction, keycode, 0);
        }

        public override void Help(Player p) {
            p.Message("%T/DefineHotkey [user-facing name] [key] [hotkey text]");
            p.Message("%HDefines a hotkey for this level.");
            p.Message("%H[user-facing name] must not have spaces.");
            p.Message("%H[hotkey text] is sent to the server unchanged.");
            p.Message("%HMake sure to use a / if it is a command.");
        }
    }

    /// <summary>
    /// Base class for commands that need to throw script errors when there are invalid user args.
    /// </summary>
    public abstract class CmdThrowableForScript : Command2 {
        public override void Use(Player p, string message, CommandData data) {
            //Don't throw errors if ran manually
            if (data.Context != CommandContext.MessageBlock) {
                try {
                    UseThrowable(p, message, data);
                } catch (ArgumentException e) {
                    p.Message("&W{0}", e.Message);
                }
                return;
            }

            //Throw errors if ran from MB (script) so it can be caught as script errors
            UseThrowable(p, message, data);
        }
        /// <summary>
        /// Override this method to implement command functionality. Throw ArgumentExceptions if user input is incorrect.
        /// </summary>
        protected abstract void UseThrowable(Player p, string message, CommandData data);
    }

    public class CmdTempBlock : CmdThrowableForScript {
        public override string name { get { return "TempBlock"; } }
        public override string shortcut { get { return ""; } }
        public override string type { get { return CommandTypes.Building; } }
        public override bool museumUsable { get { return true; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }
        public override bool LogUsage { get { return false; } }

        protected override void UseThrowable(Player p, string message, CommandData data) {
            if (!(p.group.Permission >= LevelPermission.Operator)) {
                if (!Hacks.CanUseHacks(p)) {
                    if (data.Context != CommandContext.MessageBlock) {
                        p.Message("%cYou cannot use this command manually when hacks are disabled.");
                        return;
                    }
                }
            }

            BlockID block = p.GetHeldBlock();
            int x = p.Pos.BlockX, y = (p.Pos.Y - 32) / 32, z = p.Pos.BlockZ;

            string blockWord = null;
            int coordOffset = -1;

            string[] words = message.SplitSpaces();

            bool Public = false;

            if (message.Length > 0) {
                blockWord = words[0];
                if (words.Length == 2) {
                    throw new ArgumentException(String.Format("Arg \"{0}\" has too few parts for coords, too many for only block.", message));
                } else if (words.Length == 3) {
                    coordOffset = 0; blockWord = null;
                } else if (words.Length == 4) {
                    coordOffset = 1;
                } else if (words.Length > 4) {
                    coordOffset = 1;

                    if (!CommandParser.GetBool(p, words[4], ref Public)) {
                        throw new ArgumentException(String.Format("Could not parse arg \"{0}\" as true or false for public tempblock", words[4]));
                    }
                    if (data.Context != CommandContext.MessageBlock && Public) {
                        p.Message("%cYou can't send the tempblock to all players unless the command comes from a message block.");
                        return;
                    }
                }
            }

            if (coordOffset >= 0) {
                try {
                    x = int.Parse(words[0 + coordOffset]);
                    y = int.Parse(words[1 + coordOffset]);
                    z = int.Parse(words[2 + coordOffset]);
                } catch {
                    throw new ArgumentException("Could not parse coordinates from \"" + message + "\".");
                }
            }
            if (blockWord != null) {
                if (!CommandParser.GetBlock(p, blockWord, out block)) {
                    throw new ArgumentException("There is no block \"" + blockWord + "\".");
                }
            }

            if (!CommandParser.IsBlockAllowed(p, "place ", block)) return;

            x = Clamp(x, p.level.Width);
            y = Clamp(y, p.level.Height);
            z = Clamp(z, p.level.Length);

            Player[] players = Public ? PlayerInfo.Online.Items : new[] { p };

            foreach (Player pl in players) {
                if (pl.level != p.level) { continue; }
                pl.SendBlockchange((ushort)x, (ushort)y, (ushort)z, block);
            }
        }

        static int Clamp(int value, int axisLen) {
            if (value < 0) return 0;
            if (value >= axisLen) return axisLen - 1;
            return value;
        }

        public override void Help(Player p) {
            p.Message("%T/TempBlock [block] <x> <y> <z> <public>");
            p.Message("%HPlaces a client-side block at your feet or <x> <y> <z>");
            p.Message("%HIf <public> is true, the tempblock is shown to all players in the level.");
        }

    }
    public class CmdTempChunk : CmdThrowableForScript {
        public override string name { get { return "tempchunk"; } }
        public override string shortcut { get { return "tempc"; } }
        public override string type { get { return CommandTypes.Building; } }
        public override bool museumUsable { get { return true; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }
        public override bool LogUsage { get { return false; } }

        protected override void UseThrowable(Player p, string message, CommandData data) {

            if (p.group.Permission < LevelPermission.Operator && !Hacks.CanUseHacks(p)) {
                if (data.Context != CommandContext.MessageBlock) {
                    p.Message("%cYou cannot use this command manually when hacks are disabled.");
                    return;
                }
            }
            Level startingLevel = p.level;

            if (message == "") { Help(p); return; }
            string[] words = message.Split(' ');
            if (words.Length < 9) {
                throw new ArgumentException("%cYou need to provide all 3 sets of coordinates, which means 9 numbers total.");
            }

            int x1 = 0, y1 = 0, z1 = 0, x2 = 0, y2 = 0, z2 = 0, x3 = 0, y3 = 0, z3 = 0;

            bool mistake = false;
            if (!CommandParser.GetInt(p, words[0], "x1", ref x1, 0, p.Level.Width - 1)) { mistake = true; }
            if (!CommandParser.GetInt(p, words[1], "y1", ref y1, 0, p.Level.Height - 1)) { mistake = true; }
            if (!CommandParser.GetInt(p, words[2], "z1", ref z1, 0, p.Level.Length - 1)) { mistake = true; }

            if (!CommandParser.GetInt(p, words[3], "x2", ref x2, 0, p.Level.Width - 1)) { mistake = true; }
            if (!CommandParser.GetInt(p, words[4], "y2", ref y2, 0, p.Level.Height - 1)) { mistake = true; }
            if (!CommandParser.GetInt(p, words[5], "z2", ref z2, 0, p.Level.Length - 1)) { mistake = true; }

            if (!CommandParser.GetInt(p, words[6], "x3", ref x3, 0, p.Level.Width - 1)) { mistake = true; }
            if (!CommandParser.GetInt(p, words[7], "y3", ref y3, 0, p.Level.Height - 1)) { mistake = true; }
            if (!CommandParser.GetInt(p, words[8], "z3", ref z3, 0, p.Level.Length - 1)) { mistake = true; }

            if (mistake) {
                throw new ArgumentException("Could not parse one or more tempchunk coordinate numbers.");
            }

            string errorMsg = "";
            if (x1 > x2) { errorMsg += "%cx1 cannot be greater than x2! "; mistake = true; }
            if (y1 > y2) { errorMsg += "%cy1 cannot be greater than y2! "; mistake = true; }
            if (z1 > z2) { errorMsg += "%cz1 cannot be greater than z2! "; mistake = true; }

            if (mistake) {
                errorMsg += " %HMake sure the first set of coords is on the minimum corner (press f7)";
                throw new ArgumentException(errorMsg);
            }


            bool allPlayers = false;
            if (words.Length > 9) {
                CommandParser.GetBool(p, words[9], ref allPlayers);
                if (data.Context != CommandContext.MessageBlock && allPlayers) {
                    p.Message("%cYou can't send the tempchunk to all players unless the command comes from a message block.");
                    return;
                }
            }
            bool pasteAir = true;
            if (words.Length > 10) {
                if (!CommandParser.GetBool(p, words[10], ref pasteAir)) { return; }
            }

            //    95, 33, 73, 99, 36, 75, 97, 37, 79

            BlockID[] blocks = GetBlocks(p, x1, y1, z1, x2, y2, z2);


            PlaceBlocks(p, blocks, x1, y1, z1, x2, y2, z2, x3, y3, z3, allPlayers, pasteAir, startingLevel);

        }

        public BlockID[] GetBlocks(Player p, int x1, int y1, int z1, int x2, int y2, int z2) {

            int xLen = (x2 - x1) + 1;
            int yLen = (y2 - y1) + 1;
            int zLen = (z2 - z1) + 1;

            BlockID[] blocks = new BlockID[xLen * yLen * zLen];
            int index = 0;

            for (int xi = x1; xi < x1 + xLen; ++xi) {
                for (int yi = y1; yi < y1 + yLen; ++yi) {
                    for (int zi = z1; zi < z1 + zLen; ++zi) {
                        blocks[index] = p.level.GetBlock((ushort)xi, (ushort)yi, (ushort)zi);
                        index++;
                    }
                }
            }
            return blocks;
        }

        public void PlaceBlocks(Player p, BlockID[] blocks, int x1, int y1, int z1, int x2, int y2, int z2, int x3, int y3, int z3, bool allPlayers, bool pasteAir, Level startingLevel) {

            int xLen = (x2 - x1) + 1;
            int yLen = (y2 - y1) + 1;
            int zLen = (z2 - z1) + 1;

            Player[] players = allPlayers ? PlayerInfo.Online.Items : new[] { p };

            foreach (Player pl in players) {
                if (pl.level != p.level) { continue; }

                BufferedBlockSender buffer = new BufferedBlockSender(pl);
                int index = 0;
                for (int xi = x3; xi < x3 + xLen; ++xi) {
                    for (int yi = y3; yi < y3 + yLen; ++yi) {
                        for (int zi = z3; zi < z3 + zLen; ++zi) {
                            if (p.level != startingLevel) { return; }
                            if (!pasteAir && blocks[index] == Block.Air) { index++; continue; }
                            int pos = pl.level.PosToInt((ushort)xi, (ushort)yi, (ushort)zi);
                            if (pos >= 0) { buffer.Add(pos, blocks[index]); }
                            index++;
                        }
                    }
                }
                // last few blocks 
                buffer.Flush();
            }

        }

        public override void Help(Player p) {
            p.Message("%T/TempChunk %f[x1 y1 z1] %7[x2 y2 z2] %r[x3 y3 z3] <allPlayers?true/false> <pasteAir?true/false>");
            p.Message("%HCopies a chunk of the world defined by %ffirst %Hand %7second%H coords then pastes it into the spot defined by the %rthird %Hset of coords.");
            p.Message("%H<allPlayers?true/false> is optional, and defaults to false. If true, the tempchunk changes are sent to all players in the map.");
            p.Message("%H<pasteAir?true/false> is optional, and defaults to true. If false, the tempchunk will not paste air blocks. You need to specify the first optional arg to specify this one.");
        }

    }

    public class CmdStuff : Command2 {
        public override string name { get { return "Stuff"; } }
        public override string shortcut { get { return ""; } }
        public override string type { get { return "other"; } }
        public override bool MessageBlockRestricted { get { return true; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Operator; } }
        public override CommandPerm[] ExtraPerms {
            get { return new[] { new CommandPerm(LevelPermission.Operator, "can get/take stuff without message blocks") }; }
        }

        public override void Use(Player p, string message, CommandData data) {
            p.lastCMD = "nothing2";
            if (message.Length == 0) {
                DisplayItems(p, false);
                _Help(p);
                return;
            }
            string[] args = message.SplitSpaces(2);
            string function = args[0].ToUpper();
            string functionArgs = args.Length > 1 ? args[1] : "";

            if (function == "DROP") {
                p.Message("%cTo delete stuff, use %b/drop [name]");
                return;
            }
            if (function == "LOOK" || function == "EXAMINE") {
                UseExamine(p, functionArgs);
                return;
            }
            Action unknownMsg = () => { p.Message("&WUnknown &T/stuff &Warg \"{0}\"", function); };

            if (functionArgs != "") {
                if (!(data.Context == CommandContext.MessageBlock || HasExtraPerm(p, p.Rank, 1))) {
                    unknownMsg();
                    return;
                }
                UseGiveTake(p, functionArgs, data);
                return;
            }

            unknownMsg();
            Help(p);
        }

        static void UseExamine(Player p, string itemName) {
            if (itemName == "") {
                p.Message("Please specify something to examine.");
                return;
            }
            Item item = Item.MakeInstance(p, itemName);
            if (item == null) { return; }

            if (!item.OwnedBy(p.name) || item.isVar) {
                p.Message("&cYou dont have any stuff called \"{0}\".", item.displayName);
                return;
            }
            string[] desc = item.ItemDesc; //cache
            if (desc.Length == 0) {
                p.Message("You don't notice anything particular about the {0}%S.", item.ColoredName); return;
            }

            p.Message("You examine the {0}%S...", item.ColoredName);
            Thread.Sleep(1000);
            p.MessageLines(desc.Select(line => "&e" + line));
        }

        void UseGiveTake(Player p, string message, CommandData data) {
            if (message == "") { p.Message("Expected arg LIST, GET/GIVE [ITEM_NAME], or TAKE/REMOVE [ITEM_NAME]"); return; }
            string[] args = message.ToUpper().SplitSpaces(2);
            string function = args[0];

            if (function == "LIST") { DisplayItems(p, true); return; }

            string itemName = args.Length > 1 ? args[1] : "";
            Item item = Item.MakeInstance(p, itemName);
            if (item == null) { return; }

            if (function == "GET" || function == "GIVE") { item.GiveTo(p); return; }

            if (function == "TAKE" || function == "REMOVE") { item.TakeFrom(p); return; }

            p.Message("Function &c" + function + "%S was unrecognized."); return;
        }

        static void DisplayItems(Player p, bool showVars) {
            p.Message("%eYour stuff:");

            Item[] items = Item.GetItemsOwnedBy(p.name);

            List<string> coloredItems = new List<string>(items.Length);
            int amountDisplayed = 0;
            for (int i = 0; i < items.Length; i++) {
                if (items[i].isVar && !showVars) { continue; }
                amountDisplayed++;
                coloredItems.Add(items[i].ColoredName);
            }
            if (amountDisplayed == 0) {
                p.Message("You have no stuff!"); return;
            }
            p.Message(String.Join(" &8• ", coloredItems));
        }

        public override void Help(Player p) {
            p.Message("%T/Stuff");
            p.Message("%HLists your stuff.");
            _Help(p);
            if (!HasExtraPerm(p, p.Rank, 1)) { return; }
            p.Message("%T/Stuff [anyword] GET [item]");
            p.Message("%T/Stuff [anyword] TAKE [item]");
            p.Message("%HStaff only -- get/take any item.");
            p.Message("%H[anyword] is required for backwards compatibility with the obsolete password system.");
        }

        static void _Help(Player p) {
            p.Message("%eUse %b/stuff look [item name] %eto examine items.");
            p.Message("%HTo delete stuff, use %b/drop [item name]");
        }

    }

    public class CmdDrop : Command2 {
        public override string name { get { return "drop"; } }
        public override bool MessageBlockRestricted { get { return true; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return true; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }

        public override void Use(Player p, string message, CommandData data) {
            if (message == "") { Help(p); return; }

            Item item = Item.MakeInstance(p, message);
            if (item == null) { return; }

            if (!item.OwnedBy(p.name) || item.isVar) {
                p.Message("&cYou dont have any stuff called \"{0}\".", item.displayName);
                return;
            }

            item.TakeFrom(p);
        }

        public override void Help(Player p) {
            p.Message("%T/Drop [stuff]");
            p.Message("%HDrops the /stuff you specify.");
        }
    }

    public class CmdReplyTwo : Command2 {
        public override string name { get { return "ReplyTwo"; } }
        public override string shortcut { get { return ""; } }
        public override bool MessageBlockRestricted { get { return false; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }
        public override bool LogUsage { get { return false; } }
        public const int maxReplyCount = 6;
        const CpeMessageType line1 = CpeMessageType.BottomRight3;
        const CpeMessageType line2 = CpeMessageType.BottomRight2;
        const CpeMessageType line3 = CpeMessageType.BottomRight1;

        const CpeMessageType line4 = CpeMessageType.Status1;
        const CpeMessageType line5 = CpeMessageType.Status2;
        const CpeMessageType line6 = CpeMessageType.Status3;

        public const PersistentMessagePriority replyPriority = PersistentMessagePriority.Highest;

        public override void Use(Player p, string message, CommandData data) {
            if (message == "") { Help(p); return; }
            int replyNum = -1;
            if (!CommandParser.GetInt(p, message, "Reply number", ref replyNum, 1, maxReplyCount)) { return; }
            ScriptData scriptData = Core.GetScriptData(p);
            ReplyData replyData = scriptData.replies[replyNum - 1]; //reply number is from 1-6 but the array is indexed 0-5, hence -1
            if (replyData == null) { p.Message("There's no reply option &f[{0}] &Sat the moment.", replyNum); return; }

            //reset the replies once you choose one
            scriptData.ResetReplies();

            //the script has to be ran as if from a message block
            CommandData cmdData = default(CommandData); cmdData.Context = CommandContext.MessageBlock;

            new ScriptRunner(p, p.level, replyData.scriptName, replyData.labelName, replyData.perms, false, cmdData, replyData.runArgs).Run();
        }
        public static void SetUpDone(Player p) {
            p.Message("&e(say a number to choose a response from the right →→)");
        }

        public static CpeMessageType GetReplyMessageType(int i) {
            if (i == 1) { return line1; }
            if (i == 2) { return line2; }
            if (i == 3) { return line3; }
            if (i == 4) { return line4; }
            if (i == 5) { return line5; }
            if (i == 6) { return line6; }
            return CpeMessageType.Normal;
        }

        public override void Help(Player p) {
            p.Message("&T/Reply [num]");
            p.Message("&HReplies with the option you specify.");
            p.Message("&HYou'll be prompted to use it during adventure maps.");
        }

        public static bool HandlePlayerChat(Player p, string message) {
            ScriptData scriptData = Core.GetScriptData(p);
            bool replyActive = false;
            bool notifyPlayer = false;
            for (int i = 0; i < maxReplyCount; i++) {
                if (scriptData.replies[i] != null) {
                    if (scriptData.replies[i].notifyPlayer) { notifyPlayer = true; }
                    replyActive = true;
                }
            }
            if (!replyActive) { return false; }

            string msgStripped = message.Replace("[", "");
            msgStripped = msgStripped.Replace("]", "");
            int reply = -1;
            if (NumberParser.TryParseInt(msgStripped, out reply)) {
                CommandData data2 = default(CommandData); data2.Context = CommandContext.MessageBlock;
                p.HandleCommand("replytwo", msgStripped, data2);
                p.cancelchat = true;
                return true;
            }
            //notify player how to reply if they don't choose one and one is available
            if (notifyPlayer) { SetUpDone(p); }
            return true;
        }
    }

    public class CmdItems : Command2 {
        public override string name { get { return "Items"; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Operator; } }

        public override void Use(Player p, string message, CommandData data) {
            Core.GetScriptData(p).DisplayItems();
        }
        public override void Help(Player p) {
            p.Message("%T/Items");
            p.Message("%HLists your items.");
            p.Message("Notably, items are different from &T/stuff&S because they will disappear if you leave this map.");
        }
    }

    public class CmdUpdateOsScript : Command2 {
        public override string name { get { return "OsUploadScript"; } }
        public override string shortcut { get { return "osus"; } }
        public override bool MessageBlockRestricted { get { return false; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Admin; } }
        public override bool UpdatesLastCmd { get { return false; } }

        public override void Use(Player p, string message, CommandData data) {
            if (!Script.OsAllowed(p)) { return; }
            string levelName = p.level.name; //cache the level so that it won't change if the user switches map while the command is running
            if (!LevelInfo.IsRealmOwner(p.name, levelName)) { p.Message("You can only upload scripts to maps that you own."); return; }
            if (message.Length == 0) { p.Message("%cYou need to provide a url of the file that will be used as your map's script."); return; }

            HttpUtil.FilterURL(ref message);
            byte[] webData = HttpUtil.DownloadData(message, p);
            if (webData == null) { return; }

            Script.Update(p, Script.OS_PREFIX + levelName.ToLower(), webData);
        }

        public override void Help(Player p) {
            p.Message("&T/OsUploadScript [url]");
            p.Message("&HUploads [url] as the script for your map.");
        }
    }

    //----------------------------------------------------------------------------------------------------------------------------------------
    //----------------------------------------------------------------- CORE -----------------------------------------------------------------
    //----------------------------------------------------------------------------------------------------------------------------------------
    public class CmdConvertScriptData : Command2 {
        public override string name { get { return "ConvertScriptData"; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Admin; } }

        public override void Use(Player p, string message, CommandData data) {
            //string[] words = message.SplitSpaces();
            //if (words.Length < 2) { Help(p); return; }
            //Core.ConvertToSQL(p, words[0], words[1], "FbRulesVersion");
            Core.ConvertToSQL(p, "fbrulesversion.", "fbcommon", "FbRulesVersion");
        }
        public override void Help(Player p) {
            p.Message("%T/{0} ", name);
            p.Message("%HLegacy command to convert data from script to sql database");
        }
    }
    public sealed class Core : Plugin {
        public static bool IsNA2 {
            get {
                return Server.Config.Name.StartsWith("Not Awesome 2");
            }
        }
        public static string NA2WebFileDirectory = "/home/na2/Website-Files/";

        public static string NA2WebURL = "https://notawesome.cc/";

        public static string GettingStartedURL = NA2WebURL + "docs/nas/getting-started/";
        public static string LibDocsURL        = NA2WebURL + "docs/nas/";
        public static string KeyCodeDocsURL    = NA2WebURL + "docs/nas/keycodes.txt";

        public static void MsgDev(string message, params object[] args) {
            Player debugger = PlayerInfo.FindExact(DEBUG_MESSAGE_TARGET); if (debugger == null) { return; }
            debugger.Message(message, args);
        }
        public static void MsgIfDev(Player p, string message, params object[] args) {
            if (p.name != DEBUG_MESSAGE_TARGET) return;
            p.Message(message, args);
        }

        public override string creator { get { return "Goodly"; } }
        const string DEBUG_MESSAGE_TARGET = "zoeyvinae+";
        public override string name { get { return "ccs"; } }
        public override string MCGalaxy_Version { get { return "1.9.5.0"; } }

        static readonly object scriptDataLocker = new object();

        private static Dictionary<string, ScriptData> scriptDataAtPlayer = new Dictionary<string, ScriptData>();
        public static ScriptData GetScriptData(Player p) {
            lock (scriptDataLocker) {
                ScriptData sd;
                if (scriptDataAtPlayer.TryGetValue(p.name, out sd)) { return sd; } else {
                    //throw new System.Exception("Tried to get script data for "+p.name+" but there was NOTHING there");
                    Logger.Log(LogType.SystemActivity, "ccs: This shouldn't happen, but; FAILED to GetScriptData for " + p.name + ", returning a new one.");
                    scriptDataAtPlayer[p.name] = new ScriptData(p);
                    return scriptDataAtPlayer[p.name];
                }
            }
        }

        static void CheckPlayerName(string playerName) {
            bool _throw = false;
            try {
                if (!Formatter.ValidPlayerName(null, playerName)) _throw = true;
            } catch (NullReferenceException) {
                _throw = true;
            }
            if (_throw) throw new ArgumentException(String.Format("\"{0}\" is not a valid player name.", playerName));
        }
        /// <summary>
        /// Retrieve a cached read-only list of all current packages and their values
        /// </summary>
        public static Dictionary<string, string> GetPackages(string playerName, bool saved) {
            CheckPlayerName(playerName);
            lock (scriptDataLocker) {
                ScriptData sd;
                if (scriptDataAtPlayer.TryGetValue(playerName, out sd)) {
                    if (saved) { return sd.savedData.GetPackages(); }
                    return sd.GetPackages();
                }

                if (saved) return new SavedScriptData(playerName).GetPackages();
                return new Dictionary<string, string>();
            }
        }
        /// <summary>
        /// Retrieve package data from Script for an online or offline player.
        /// Internal due to issues with plugin dependencies keeping cached versions of ccs.dll when this plugin is reloaded
        /// </summary>
        internal static string GetData(string playerName, string stringName, RunnerPerms perms, string scriptName) {
            CheckPlayerName(playerName);
            lock (scriptDataLocker) {
                ScriptData sd;
                if (scriptDataAtPlayer.TryGetValue(playerName, out sd)) {
                    return sd.GetString(stringName, perms, scriptName); //OK to throw as calling plugin must deal with this
                }
                return new SavedScriptData(playerName).GetString(stringName, perms, scriptName);
            }
        }
        /// <summary>
        /// Set package data in Script for an online or offline player. Note that setting a non-saved variable on an offline player does nothing.
        /// Internal due to issues with plugin dependencies keeping cached versions of ccs.dll when this plugin is reloaded
        /// </summary>
        internal static void SetData(string playerName, string stringName, string value, RunnerPerms perms, string scriptName) {
            CheckPlayerName(playerName);
            lock (scriptDataLocker) {
                ScriptData sd;
                if (scriptDataAtPlayer.TryGetValue(playerName, out sd)) {
                    sd.SetString(stringName, value, perms, scriptName); //OK to throw as calling plugin must deal with this
                }
                new SavedScriptData(playerName).SetString(stringName, value, perms, scriptName);
            }
        }
        internal static void ConvertToSQL(Player p, string stringName, string scriptName, string sqlColumnName) {
            int moved = 0;

            //SQLData.Register(sqlColumnName);


            lock (scriptDataLocker) {
                foreach (Player pl in PlayerInfo.Online.Items) {
                    ScriptData sd;
                    if (scriptDataAtPlayer.TryGetValue(pl.name, out sd)) {
                        sd.Save(); //flush any RAM-only data to disk to ensure it isn't missed when converting
                    }
                }

                DirectoryInfo d = new DirectoryInfo(SavedScriptData.savePath);
                DirectoryInfo[] inventories = d.GetDirectories();
                p.Message("There are {0} directories.", inventories.Length);
                for (int i = 0; i < inventories.Length; i++) {
                    DirectoryInfo inv = inventories[i];
                    //p.Message(inv.Name);
                    //if (!Directory.Exists(SavedScriptData.savePath + inv.Name )) continue;
                    SavedScriptData data = new SavedScriptData(inv.Name);
                    string value = data.GetString(stringName, RunnerPerms.Staff, scriptName);
                    if (value == "") continue;

                    //if (inv.Name == "zoeyvinae+") {
                        //p.Message("&e{0}, {1}", inv.Name, value);
                        //SQLData.Write(inv.Name, sqlColumnName, value);
                        SetData(inv.Name, stringName, "", RunnerPerms.Staff, scriptName);
                    //}

                    moved++;
                    if (moved < 20) {
                        p.Message("{0}, {1}", inv.Name, value);
                    }
                }
            }
            p.Message("---");
            p.Message("DONE, moved {0}", moved);
        }


        public static Command tempBlockCmd;
        public static Command tempChunkCmd;
        public static Command stuffCmd;
        public static Command runscriptCmd;
        public static Command osRunscriptCmd;

        static List<Command> cmds = new List<Command> {
            new CmdDrop(),
            new CmdDebugScript(), new CmdReplyTwo(), new CmdItems(), new CmdUpdateOsScript(), new CmdDownloadScript(),
            new KeybindCommand(), new CmdDefineHotkey(), new CmdScriptAction(), new CmdOsScriptAction(), new CmdCancelScripts(),
        };

        static Command _boostCmd = null;
        public static Command boostCmd {
            get { if (_boostCmd == null) { _boostCmd = Command.Find("boost"); } return _boostCmd; }
        }

        static Command _effectCmd = null;
        public static Command effectCmd {
            get { if (_effectCmd == null) { _effectCmd = Command.Find("effect"); } return _effectCmd; }
        }

        public const string inputProp = "input";
        static string[] inputPropDesc = new string[] {
            "[scriptname]",
            "which script /input runs (non OS)",
            "also which script will be ran for #onExit (non OS)",
        };

        public const string multiPlayerProp = "script_multiplayer";
        static string[] multiPlayerPropDesc = new string[] {
            "[true/false]",
            "If true, multiplayer features are enabled in scripting."
        };

        public override void Load(bool startup) {
            ExtraLevelProps.ExtraLevelProps.Register(name, inputProp, LevelPermission.Operator, inputPropDesc, null);
            RunnerPerms.Load(name);
            ExtraLevelProps.ExtraLevelProps.Register(name, multiPlayerProp, LevelPermission.Operator, multiPlayerPropDesc, ExtraLevelProps.ExtraLevelProps.OnPropChangingBool);

            Script.PluginLoad();
            ScriptActions.PluginLoad();
            ReadOnlyPackages.PluginLoad();
            Docs.PluginLoad();
            Keybinds.PluginLoad();
            PersistentAnnouncements.PluginLoad();

            cmds.Add(tempBlockCmd = new CmdTempBlock());
            cmds.Add(tempChunkCmd = new CmdTempChunk());
            cmds.Add(stuffCmd = new CmdStuff());
            cmds.Add(runscriptCmd = new CmdScript());
            cmds.Add(osRunscriptCmd = new CmdOsScript());

            foreach (Command cmd in cmds) { Command.Register(cmd); }

            OnPlayerFinishConnectingEvent.Register(OnPlayerFinishConnecting, Priority.High);
            OnInfoSwapEvent.Register(OnInfoSwap, Priority.Low);
            OnJoinedLevelEvent.Register(OnJoinedLevel, Priority.High);
            OnJoiningLevelEvent.Register(OnJoiningLevel, Priority.High);
            OnPlayerSpawningEvent.Register(OnPlayerSpawning, Priority.High);
            OnChangedZoneEvent.Register(OnChangedZone, Priority.High);
            OnLevelRenamedEvent.Register(OnLevelRenamed, Priority.Low);
            OnLevelUnloadEvent.Register(OnLevelUnload, Priority.Low);
            OnPlayerChatEvent.Register(OnPlayerChat, Priority.High);
            OnPlayerCommandEvent.Register(OnPlayerCommand, Priority.High);
            OnPlayerDisconnectEvent.Register(OnPlayerDisconnect, Priority.Low);
            OnPlayerMoveEvent.Register(OnPlayerMove, Priority.Low);
            OnPlayerClickEvent.Register(OnPlayerClick, Priority.Low);
            OnNotifyActionEvent.Register(OnNotifyAction, Priority.Normal);

            foreach (Player pl in PlayerInfo.Online.Items) {
                OnPlayerFinishConnecting(pl);
            }

            Chat.MessageGlobal("Script plugin reloaded. If you're in an adventure map, you may need to rejoin it.");
        }
        public override void Unload(bool shutdown) {
            ExtraLevelProps.ExtraLevelProps.Unregister(inputProp);
            RunnerPerms.Unload();
            ExtraLevelProps.ExtraLevelProps.Unregister(multiPlayerProp);

            PersistentAnnouncements.PluginUnload();

            foreach (Command cmd in cmds) { Command.Unregister(cmd); }

            OnPlayerFinishConnectingEvent.Unregister(OnPlayerFinishConnecting);
            OnInfoSwapEvent.Unregister(OnInfoSwap);
            OnJoinedLevelEvent.Unregister(OnJoinedLevel);
            OnJoiningLevelEvent.Unregister(OnJoiningLevel);
            OnPlayerSpawningEvent.Unregister(OnPlayerSpawning);
            OnChangedZoneEvent.Unregister(OnChangedZone);
            OnLevelRenamedEvent.Unregister(OnLevelRenamed);
            OnPlayerChatEvent.Unregister(OnPlayerChat);
            OnPlayerCommandEvent.Unregister(OnPlayerCommand);
            OnPlayerDisconnectEvent.Unregister(OnPlayerDisconnect);
            OnPlayerMoveEvent.Unregister(OnPlayerMove);
            OnPlayerClickEvent.Unregister(OnPlayerClick);
            OnNotifyActionEvent.Unregister(OnNotifyAction);

            SaveAllPlayerData();
            scriptDataAtPlayer.Clear();
        }
        static void SaveAllPlayerData() {
            Player[] players = PlayerInfo.Online.Items;
            foreach (Player p in players) {
                SavePlayerData(p);
            }
        }

        static void OnPlayerFinishConnecting(Player p) {
            //Logger.Log(LogType.SystemActivity, "ccs CONECTING " + p.name + " : " + Environment.StackTrace);

            lock (scriptDataLocker) { //only one thread should access this at a time
                if (scriptDataAtPlayer.ContainsKey(p.name)) {
                    //this happens when they Reconnect.
                    scriptDataAtPlayer[p.name].UpdatePlayerReference(p);
                    Logger.Log(LogType.SystemActivity, "ccs ScriptData already exists for player: " + p.name);
                    return;
                }
                scriptDataAtPlayer[p.name] = new ScriptData(p);
            }
        }
        static void OnPlayerDisconnect(Player p, string reason) {
            if (reason.StartsWith("(Reconnecting")) {
                Logger.Log(LogType.SystemActivity, "ccs is not clearing scriptdata due to player reconnecting: " + p.name);
                return;
            }

            ScriptRunner.RunOnExit(p, p.level);
            SavePlayerData(p);
            scriptDataAtPlayer.Remove(p.name);
        }
        static void SavePlayerData(Player p) {
            ScriptData data;
            if (!scriptDataAtPlayer.TryGetValue(p.name, out data)) { return; }
            data.Save();
        }
        /// <summary>
        /// Runs after OnPlayerSpawning which resets script variables
        /// </summary>
        public static void OnJoinedLevel(Player p, Level prevLevel, Level lvl, ref bool announce) {
            if (prevLevel == null) { return; }
            ScriptRunner.RunOnExit(p, prevLevel);
        }
        public static void OnJoiningLevel(Player p, Level lvl, ref bool canJoin) {
            if (ScriptRunner.RunAccessControl(p, lvl.name)) {
                canJoin = false;
                lvl.AutoUnload();
            }

            if (canJoin) {
                ScriptData data = GetScriptData(p);
                data.RevertSkin(false);
            }
        }
        static void OnPlayerSpawning(Player p, ref Position pos, ref byte yaw, ref byte pitch, bool respawning) {
            if (respawning) { return; } //Only call when spawning in a new level

            //Reset cinematic gui when changing levels
            ScriptActions.Gui.ResetFor(p);

            //clear all persistent chat lines at the priority used by cpemessage in script
            for (int i = 1; i < CmdReplyTwo.maxReplyCount + 1; i++) {
                CpeMessageType type = CmdReplyTwo.GetReplyMessageType(i);
                if (type != CpeMessageType.Normal) { p.SendCpeMessage(type, "", ScriptRunner.CpeMessagePriority); }
            }

            ScriptData data;
            if (scriptDataAtPlayer.TryGetValue(p.name, out data)) {
                data.OnPlayerSpawning(); //Reset script variables, cancel running scripts, etc
            }

            //run the #onJoin label for this level if it exists
            ScriptRunner.RunOnJoin(p, p.level);
        }
        static void OnChangedZone(Player p) {
            ScriptData scriptData = GetScriptData(p);
            if (scriptData.zoneChangedEvents.async == null) { return; }
            Sevent sevent = scriptData.zoneChangedEvents.async;
            if (sevent.level != p.level) return;

            List<string> runArgs = new List<string>();
            if (p.ZoneIn != null) {
                runArgs.Add(p.ZoneIn.Config.Name);
            }

            CommandData data = sevent.GetCommandData(p.Pos.FeetBlockCoords);

            new ScriptRunner(p, sevent.level, sevent.scriptName, sevent.scriptLabel, sevent.perms, true, data, runArgs).RunOnNewThread();
        }
        static void OnInfoSwap(string source, string dest) {
            string sourcePath = SavedScriptData.savePath + source;
            string destPath = SavedScriptData.savePath + dest;
            string backupPath = SavedScriptData.savePath + "temporary-info-swap";
            //Chat.MessageOps("info swap event: "+sourcePath+" and "+destPath+"");

            if (Directory.Exists(sourcePath)) {
                Directory.Move(sourcePath, backupPath);
            }
            if (Directory.Exists(destPath)) {
                Directory.Move(destPath, sourcePath);
            }
            if (Directory.Exists(backupPath)) {
                Directory.Move(backupPath, destPath);
            }
        }
        static void OnLevelRenamed(string srcMap, string dstMap) {
            Script.OnLevelRenamed(srcMap, dstMap);
        }
        static void OnLevelUnload(Level lvl, ref bool cancel) {
            Script.OnLevelUnload(lvl, ref cancel);
        }
        static void OnPlayerChat(Player p, string message) {
            //If reply is used,don't run the rest of this junk
            if (CmdReplyTwo.HandlePlayerChat(p, message)) { return; }

            ScriptData scriptData = GetScriptData(p);
            if (!scriptData.chatEvents.active) { return; }

            Sevent sevent = scriptData.chatEvents.sync;
            if (sevent == null) { return; }

            ScriptActions.ChatEvent.ChatEventArgs args = (ScriptActions.ChatEvent.ChatEventArgs)sevent.arg;
            string chatEventLabel = args.onChatLabel;
            string[] phrases = args.phrases;

            double[] similarities = new double[phrases.Length];
            for (int i = 0; i < phrases.Length; i++) {
                similarities[i] = StringUtils.CalculateSimilarity(message.StripPunctuation(), phrases[i].StripPunctuation());
            }

            List<string> runArgs = new List<string>() { message };
            foreach (double sim in similarities) {
                runArgs.Add(sim.ToString());
            }

            scriptData.SetString("cancelchat", "", sevent.perms, sevent.scriptName);

            CommandData data = sevent.GetCommandData(p.Pos.FeetBlockCoords);
            Level level = p.level; //Cache level so it doesn't change between labels

            new ScriptRunner(p, level, sevent.scriptName, sevent.scriptLabel, sevent.perms, false, data, runArgs).Run();

            if (scriptData.GetString("cancelchat", sevent.perms, sevent.scriptName).ToLower() == "true") p.cancelchat = true;

            new ScriptRunner(p, level, sevent.scriptName, chatEventLabel, sevent.perms, false, data, runArgs).RunOnNewThread();
        }

        static void OnPlayerCommand(Player p, string cmd, string message, CommandData data) {
            Script.OnPlayerCommand(p, cmd, message, data);
        }
        static void OnPlayerMove(Player p, Position next, byte yaw, byte pitch, ref bool cancel) {
            OnPlayerMove_LookAtCoords(p);
            OnPlayerMove_CoordChanged(p, next);
        }
        static void OnPlayerMove_LookAtCoords(Player p) {
            ScriptData scriptData = GetScriptData(p); if (scriptData == null) { return; }
            if (scriptData.stareCoords != null) {
                ScriptRunner.LookAtCoords(p, (Vec3S32)scriptData.stareCoords);
            }
        }
        static void OnPlayerMove_CoordChanged(Player p, Position next) {
            ScriptData data = GetScriptData(p);
            if (data.coordChangedEvents == null) return;

            Vec3S32 newCoords = next.FeetBlockCoords;
            if (data.coordChangedEvents.data is Vec3S32 && (Vec3S32)data.coordChangedEvents.data == newCoords) {
                return;
            }
            data.coordChangedEvents.data = newCoords;

            RunSevent(p, data.coordChangedEvents.sync,  next.FeetBlockCoords, null);
            RunSevent(p, data.coordChangedEvents.async, next.FeetBlockCoords, null);
        }

        static void OnPlayerClick
        (Player p,
        MouseButton button, MouseAction action,
        ushort yaw, ushort pitch,
        byte entity, ushort x, ushort y, ushort z,
        TargetBlockFace face) {

            if (action != MouseAction.Pressed) { return; }
            if (p.level.Config.Deletable || p.level.Config.Buildable) { return; }

            ScriptData data = GetScriptData(p);

            if (!data.clickEvents.active) { return; }

            Vec3S32 coords = new Vec3S32(x, y, z);

            TriggerContext ctx = new ClickContext(button, action, yaw, pitch, entity, x, y, z, face);

            RunSevent(p, data.clickEvents.sync, coords, ctx);
            RunSevent(p, data.clickEvents.async, coords, ctx);
        }

        static void OnNotifyAction(Player p, NotifyAction action) {

            ScriptData data = GetScriptData(p);
            if (!data.clientActionEvents.active) { return; }

            TriggerContext ctx = new ClientActionContext(action);
            RunSeventSynchronously(p, data.clientActionEvents.sync,  p.Pos.FeetBlockCoords, ctx, data.clientActionLocker);
            RunSevent(p, data.clientActionEvents.async, p.Pos.FeetBlockCoords, ctx);
        }

        static void RunSevent(Player p, Sevent sevent, Vec3S32 MBCoords, TriggerContext ctx) {
            if (sevent == null || sevent.level != p.level) return;

            bool repeatable = sevent.threadingType == Sevent.ThreadingType.Async;
            new ScriptRunner(p, sevent.level, sevent.scriptName, sevent.scriptLabel, sevent.perms, repeatable, sevent.GetCommandData(MBCoords), null, ctx).RunOnNewThread();
        }
        /// <summary>
        /// The sevent to be run will entirely complete before the next one with the same locker will run. If multiple are queued while one is not finished, waits via thread locking
        /// </summary>
        static void RunSeventSynchronously(Player p, Sevent sevent, Vec3S32 MBCoords, TriggerContext ctx, object locker) {
            if (sevent == null || sevent.level != p.level) return;
            new ScriptRunner(p, sevent.level, sevent.scriptName, sevent.scriptLabel, sevent.perms, false, sevent.GetCommandData(MBCoords), null, ctx).RunSynchronously(locker);
        }
    }
    public static class StringUtils {

        public static string StripPunctuation(this string message) {
            StringBuilder sb = new StringBuilder(message.Length);
            foreach (char c in message) {
                if (AlphabetOrNumeral(c)) sb.Append(c);
            }
            return sb.ToString().Trim();
        }
        static bool AlphabetOrNumeral(char c) {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        /// <summary>
        /// Calculates the similarity, from 0 to 1, between two caselessly compared strings.
        /// </summary>
        public static double CalculateSimilarity(string source, string target) {
            source = source.ToLower(); target = target.ToLower();
            if ((source == null) || (target == null)) return 0.0;
            if ((source.Length == 0) || (target.Length == 0)) return 0.0;
            if (source == target) return 1.0;

            int stepsToSame = ComputeLevenshteinDistance(source, target);
            return (1.0 - ((double)stepsToSame / (double)Math.Max(source.Length, target.Length)));
        }

        //https://social.technet.microsoft.com/wiki/contents/articles/26805.c-calculating-percentage-similarity-of-2-strings.aspx
        static int ComputeLevenshteinDistance(string source, string target) {
            if ((source == null) || (target == null)) return 0;
            if ((source.Length == 0) || (target.Length == 0)) return 0;
            if (source == target) return source.Length;

            int sourceWordCount = source.Length;
            int targetWordCount = target.Length;

            // Step 1
            if (sourceWordCount == 0)
                return targetWordCount;

            if (targetWordCount == 0)
                return sourceWordCount;

            int[,] distance = new int[sourceWordCount + 1, targetWordCount + 1];

            // Step 2
            for (int i = 0; i <= sourceWordCount; distance[i, 0] = i++) ;
            for (int j = 0; j <= targetWordCount; distance[0, j] = j++) ;

            for (int i = 1; i <= sourceWordCount; i++) {
                for (int j = 1; j <= targetWordCount; j++) {
                    // Step 3
                    int cost = (target[j - 1] == source[i - 1]) ? 0 : 1;

                    // Step 4
                    distance[i, j] = Math.Min(Math.Min(distance[i - 1, j] + 1, distance[i, j - 1] + 1), distance[i - 1, j - 1] + cost);
                }
            }

            return distance[sourceWordCount, targetWordCount];
        }

        /// <summary>
        /// TODO better name idk I'm self taught
        /// </summary>
        public class Token {
            public readonly string value;
            public readonly bool literal;
            public Token(string value, bool literal) {
                this.value = value;
                this.literal = literal;
            }
        }
        /// <summary>
        /// Get a list of tokens split by a deliminator of either spaces or enclosing quotes.
        /// If a token was inside of quotes, it will be marked as literal
        /// </summary>
        public static List<Token> SplitQuotes(string merged) {
            // "Hello",    did you "do it" , yet?
            // ->
            // [Hello]
            // ,
            // did
            // you
            // [do it]
            // ,
            // yet?

            List<Token> phrases = new List<Token>();

            StringBuilder sb = new StringBuilder(8);
            bool inQuote = false;
            foreach (char c in merged) {
                if (c == '\"') {
                    if (inQuote) {
                        phrases.Add(new Token(sb.ToString(), true));
                        sb.Clear();
                    }
                    inQuote = !inQuote;
                    continue;
                }

                if (!inQuote && c == ' ') {
                    if (sb.Length > 0) {
                        phrases.Add(new Token(sb.ToString(), false));
                        sb.Clear();
                    }
                    continue;
                }
                sb.Append(c);
            }
            //Last non quoted word
            if (sb.Length > 0) { phrases.Add(new Token(sb.ToString(), false)); }

            return phrases;
        }
    }

    public class CmdScript : Command2 {
        public override string name { get { return "Script"; } }
        public override string shortcut { get { return ""; } }
        public override bool MessageBlockRestricted { get { return true; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }
        public override bool UpdatesLastCmd { get { return false; } }
        public override bool LogUsage { get { return false; } }
        public override CommandPerm[] ExtraPerms {
            get { return new[] { new CommandPerm(LevelPermission.Operator, "can run scripts without message blocks") }; }
        }

        //script #tallyEggs
        //script egg2021 #tallyEggs repeatable
        //script egg2021 #tallyEggs|some|run|args repeatable
        public override void Use(Player p, string message, CommandData data) {
            if (!(data.Context == CommandContext.MessageBlock || CheckExtraPerm(p, data, 1))) { return; }

            if (message.Length == 0) { Help(p); return; }
            string[] args = message.SplitSpaces();
            int argsOffset = 0;
            string scriptName;
            if (args[0].StartsWith("#")) { //if the script name is omitted, assume it is identical to map name
                scriptName = p.level.name;
                argsOffset = -1;
            } else {
                if (args.Length < 2) { p.Message("You need to provide a script name and a label, or only a label."); return; }
                scriptName = args[0];
            }

            string startLabel;
            List<string> runArgs;
            ScriptRunner.UnsplitLabelAndRunArgs(args[1 + argsOffset], out startLabel, out runArgs, true);

            bool repeatable = (args.Length > 2 + argsOffset && args[2 + argsOffset] == "repeatable");

            new ScriptRunner(p, p.level, scriptName, startLabel, RunnerPerms.Staff, repeatable, data, runArgs).Run();
        }

        public const string labelHelp = "%HLabels are case sensitive and must begin with #";
        public override void Help(Player p) {
            p.Message("%T/Script <script name> [starting label]");
            p.Message("%HRuns a script at the given label.");
            p.Message("If no script name is given, the map's name is used as the script name.");
            HelpBody(p);
        }
        public static void HelpBody(Player p) {
            p.Message(labelHelp);
            p.Message("This command is used in adventure map message blocks for extended functionality.");
            p.Message("In order to use this command you need to write and upload a script to your map.");
            p.Message("For more information, please read the guide:");
            p.Message(Core.GettingStartedURL);
        }
    }
    public class CmdOsScript : CmdScript {
        public override string name { get { return "OsScript"; } }
        public override string shortcut { get { return "oss"; } }
        public override bool MessageBlockRestricted { get { return false; } }
        public override bool LogUsage { get { return false; } }

        //osscript #tallyEggs repeatable
        //osscript #tallyEggs|some|run|args repeatable
        public override void Use(Player p, string message, CommandData data) {
            if (!Script.OsAllowed(p)) { return; }

            //Cache level so that the player cannot switch levels after the permission check has ran but before the script itself runs
            Level level = p.level;

            if (!(data.Context == CommandContext.MessageBlock || LevelInfo.IsRealmOwner(p.name, level.name) || p.group.Permission >= LevelPermission.Operator)) {
                p.Message("You can only use &T/{0} &Sif it is in a message block or you are the map owner.", name);
                return;
            }
            if (message.Length == 0) { Help(p); return; }
            string[] args = message.SplitSpaces();
            string scriptName = Script.OS_PREFIX + level.name;

            string startLabel;
            List<string> runArgs;
            ScriptRunner.UnsplitLabelAndRunArgs(args[0], out startLabel, out runArgs, true);

            bool repeatable = (args.Length > 1 && args[1] == "repeatable");

            new ScriptRunner(p, level, scriptName, startLabel, new RunnerPerms(level), repeatable, data, runArgs).Run();
        }

        public override void Help(Player p) {
            p.Message("%T/OsScript [starting label]");
            p.Message("%HRuns the os map's script at the given label.");
            HelpBody(p);
        }
    }

    public class CmdScriptAction : Command2 {
        public override string name { get { return "ScriptAction"; } }
        public override string shortcut { get { return "saction"; } }
        public override bool MessageBlockRestricted { get { return true; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Admin; } }
        public override bool UpdatesLastCmd { get { return false; } }
        public override bool LogUsage { get { return false; } }

        protected virtual RunnerPerms GetPerms(Level level) { return RunnerPerms.Staff; }
        protected virtual bool Allowed(Player p, Level level) {
            return true;
        }

        public override void Use(Player p, string message, CommandData data) {
            if (message.Length == 0) { Help(p); return; }

            Level level = p.level; //Cache level so it can't change from another thread after permission is checked
            if (!Allowed(p, level)) { return; }

            const string Label = "#main";
            try {
                List<string> lines = new List<string> { Label };

                message = message.Replace("; ", ";");
                lines.AddRange(message.Split(new char[] { ';' }));
                lines.Add(new ScriptActions.Quit().name);

                Script script = new Script(p, "TempScript", lines.ToArray());

                ScriptRunner run = new ScriptRunner(p, level, script, Label, GetPerms(level), false, data, null);
                run.Run();
            } catch (ArgumentException) {

            }
        }
        public override void Help(Player p) {
            p.Message("&T/{0} <if statement> [action] <action args>", name);
            p.Message("&HRuns a script action.");
            p.Message("&HConvenience command if you just need to run a script action without writing a new script file.");
            p.Message("&HYou can run multiple lines by splitting the message with the ; character.");
        }
    }
    public class CmdOsScriptAction : CmdScriptAction {
        public override string name { get { return "OsScriptAction"; } }
        public override string shortcut { get { return "osa"; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }

        protected override RunnerPerms GetPerms(Level level) { return new RunnerPerms(level); }
        protected override bool Allowed(Player p, Level level) {
            if (!LevelInfo.IsRealmOwner(p.name, level.name)) {
                p.Message("You may only run &T{0} &Sif you are the map owner.", name);
                return false;
            }
            return true;
        }
    }

    public class CmdDebugScript : Command2 {
        public override string name { get { return "DebugScript"; } }
        public override string shortcut { get { return ""; } }
        public override bool MessageBlockRestricted { get { return false; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Admin; } }
        public override bool UpdatesLastCmd { get { return false; } }

        public override void Use(Player p, string message, CommandData data) {
            if (!(LevelInfo.IsRealmOwner(p.name, p.level.name) || p.group.Permission >= LevelPermission.Operator)) {
                p.Message("You can only use %b/{0} %Sif you are the map owner.", name);
                return;
            }

            if (message.Length == 0) { Help(p); return; }
            string[] args = message.SplitSpaces();

            bool debug = false;
            int delay = 0;
            if (!CommandParser.GetBool(p, args[0], ref debug)) { return; }
            if (args.Length > 1 && !CommandParser.GetInt(p, args[1], "debug millisecond delay", ref delay, 0)) { return; }

            ScriptData scriptData = Core.GetScriptData(p);
            scriptData.debugging = debug;
            scriptData.debuggingDelay = delay;
            p.Message("Script debugging mode is now {0}&S{1}", debug ? "&atrue" : "&cfalse", debug ? " with &b" + delay + "&S added delay." : "");
        }

        public override void Help(Player p) {
            p.Message("&T/DebugScript [true/false] <milliseconds>");
            p.Message("&HStarts or stops script debugging mode");
            p.Message("&HMakes script print every action it does to chat with optional added <milliseconds> delay after each action.");
        }
    }
    public class CmdCancelScripts : Command2 {
        public override string name { get { return "CancelScripts"; } }
        public override string shortcut { get { return ""; } }
        public override bool MessageBlockRestricted { get { return false; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return false; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Admin; } }
        public override bool UpdatesLastCmd { get { return false; } }

        public override void Use(Player p, string message, CommandData data) {
            if (!(LevelInfo.IsRealmOwner(p.name, p.level.name) || p.group.Permission >= LevelPermission.Operator)) {
                p.Message("You can only use %b/{0} %Sif you are the map owner.", name);
                return;
            }

            ScriptData scriptData = Core.GetScriptData(p);
            List<string> cancelled = scriptData.CancelScripts(true);
            foreach (string desc in cancelled) {
                p.Message("&WTerminated script &7{0}", desc);
            }
            p.Message("Terminated a total of &b{0}&S running scripts!", cancelled.Count);
        }

        public override void Help(Player p) {
            p.Message("&T/CancelScripts");
            p.Message("&HTerminates all scripts that are currently running for you.");
        }
    }
    public class CmdDownloadScript : CmdScript {
        static string hashword = "CHANGETHIS";
        public override string name { get { return "DownloadScript"; } }
        public override string shortcut { get { return ""; } }
        public override bool MessageBlockRestricted { get { return true; } }
        public override bool LogUsage { get { return true; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Admin; } }

        public override void Use(Player p, string message, CommandData data) {
            if (!Core.IsNA2) {
                p.Message("This command can't be used on &b{0}&S because it uses unique web services that are only available on Not Awesome 2. Sorry!", Server.Config.Name);
                return;
            }
            if (!Script.OsAllowed(p)) { return; }
            if (!(data.Context == CommandContext.MessageBlock || LevelInfo.IsRealmOwner(p.name, p.level.name) || p.group.Permission >= LevelPermission.Operator)) {
                p.Message("You can only use %b/{0} %Sif you are the map owner.", name);
                return;
            }
            if (!Directory.Exists(directory)) { Directory.CreateDirectory(directory); }
            string scriptPath = Script.FullPath(Script.OS_PREFIX + p.level.name.ToLower());
            if (!File.Exists(scriptPath)) { p.Message("&cNo os script has been uploaded to {0}&c.", p.level.ColoredName); return; }

            try {
                File.Copy(scriptPath, fullPath(p.level), true);
            } catch (System.Exception e) {
                p.Message("&cAn error occurred while retrieving your script:");
                p.Message(e.Message);
                return;
            }
            p.Message("Your {0}&S script has been prepared for download. You may download the copy from here:", p.level.ColoredName);
            p.Message(url(p.level));
        }


        static string fullPath(Level level) { return directory + fileName(level); }
        static string directory { get { return Core.NA2WebFileDirectory + folder; } }
        static string folder { get { return "osscripts/"; } }
        static string fileName(Level level) { return level.name.ToLower() + "-" + GetMD5(level) + Script.EXT; }
        static string url(Level level) { return Core.NA2WebURL + folder + fileName(level); }

        static string GetMD5(Level level) {
            string input = (level.name.ToLower() + hashword).GetHashCode().ToString();
            using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create()) {
                byte[] inputBytes = Encoding.ASCII.GetBytes(input);
                byte[] hashBytes = md5.ComputeHash(inputBytes);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < hashBytes.Length; i++) {
                    sb.Append(hashBytes[i].ToString("X2"));
                }
                string end = "";
                int i2 = 0;
                foreach (char c in sb.ToString().ToCharArray()) {
                    if (i2 % 6 == 0) end += c;
                    i2++;
                }
                return end;
            }
        }

        public override void Help(Player p) {
            p.Message("%T/DownloadScript");
            p.Message("%HAllows you to download the os script of your map.");
        }
    }


    public class Script {

        public const string EXT = ".nas";
        const string PATH = "scripts/";
        public const string OS_PREFIX = "os/";
        public const string PATH_OS = PATH + OS_PREFIX;

        public static string FullPath(string scriptName) { return PATH + scriptName + EXT; }

        public static bool OsAllowed(Player p) {
            bool allowed = Server.Config.ClassicubeAccountPlus;
            if (!allowed) {
                p.Message("OS scripts (/oss) are not allowed on this server because it does not use ClassicubeAccountPlus config.");
                p.Message("This is required for script to be able to detect which levels are os maps.");
            }
            return allowed;
        }

        /// <summary>
        /// Key is script name, e.g. os/goodlyay+ or fbcommon, value is Script
        /// </summary>
        static Dictionary<string, Script> loadedScripts = new Dictionary<string, Script>();
        static readonly object locker = new object();

        public static void PluginLoad() {
            Directory.CreateDirectory(PATH);
            Directory.CreateDirectory(PATH_OS);
        }
        public static Script Get(Player p, string scriptName) {
            scriptName = scriptName.ToLower();
            Script script = null;

            string fullPath = FullPath(scriptName);
            if (!File.Exists(fullPath)) { p.Message("&cThere is no script \"{0}\"!", scriptName); return null; }

            lock (locker) {
                DateTime fileTime = File.GetLastWriteTimeUtc(fullPath);

                if (loadedScripts.TryGetValue(scriptName, out script)) {
                    if (script.compileDate > fileTime) return script;
                }
            }

            script = CompileScript(p, scriptName, fullPath);
            if (script != null) {
                lock (locker) { loadedScripts[scriptName] = script; }
                //p.Message("Compiled script {0}.", scriptName);
            }

            return script;
        }
        /// <summary>
        /// Path must be fully qualified including extension
        /// </summary>
        static Script CompileScript(Player p, string scriptName, string path) {

            Script script = new Script(scriptName);

            script.includedPaths = new List<string>();
            script.includedPaths.Add(path); //Add self

            string[] scriptLines = GetLines(p, scriptName, path, -1);
            if (scriptLines == null) { return null; }

            if (!script.AddFile(p, scriptName, scriptLines)) { return null; }

            script.includedPaths = null;
            return script;
        }
        static string[] GetLines(Player p, string scriptName, string path, int lineNumber) {
            lock (locker) {
                if (!File.Exists(path)) {
                    CompileError(p, scriptName, lineNumber, "Script file for {0} does not exist.", path); return null;
                }
                string[] scriptLines;
                try {
                    scriptLines = File.ReadAllLines(path);
                } catch (IOException e) {
                    CompileError(p, scriptName, -1, "file read/write error: ({0})", e.Message); return null;
                }
                if (scriptLines.Length == 0) { CompileError(p, scriptName, -1, "script \"{0}\" has no contents!", scriptName); return null; }
                return scriptLines;
            }
        }
        bool AddFile(Player p, string scriptName, string[] scriptLines) {

            Uses uses = new Uses(); //This lives on in the ScriptLines added from this file

            //p.Message("Adding file {0} to {1}", scriptName, name);

            int lineNumber = 0;
            foreach (string lineRead in scriptLines) {
                lineNumber++;
                string line = lineRead.Trim();

                if (line.Length == 0 || line.StartsWith("//")) { continue; }

                if (uses.ReadLine(line)) { continue; }

                if (line.StartsWith("include")) {
                    //Should be fine, this was a hack fix for bad includedPaths setup for scriptaction
                    //if (includedPaths == null) {
                    //    CompileError(p, scriptName, lineNumber, "This script does not support include");
                    //    return false;
                    //}
                    string[] bits = line.SplitSpaces();
                    if (bits.Length != 2) {
                        CompileError(p, scriptName, lineNumber, "Include statement only accepts one argument which is the script to be included.");
                        return false;
                    }

                    string includeScriptName = bits[1];
                    string includePath = FullPath(includeScriptName);
                    if (includedPaths.Contains(includePath)) {
                        //p.Message("{0} was already included, ignoring", includeScriptName);
                        continue;
                    }

                    includedPaths.Add(includePath);

                    string[] includeLines = GetLines(p, scriptName, includePath, lineNumber);
                    if (includeLines == null) { return false; }
                    if (!CanInclude(p, scriptName, includeScriptName, lineNumber, includeLines)) { return false; }

                    if (!AddFile(p, includeScriptName, includeLines)) { return false; }
                    continue;
                }

                if (line[0] == '#') {
                    if (line.Contains('|')) { CompileError(p, scriptName, lineNumber, "Declaring labels with pipe character | is not allowed."); return false; }
                    if (labels.ContainsKey(line)) {
                        CompileError(p, scriptName, lineNumber,
                        "Label \"" + line.EscapeCurlyBraces() + "\" appears more than once, but every label must be unique.");
                        return false;
                    }
                    labels[line] = actions.Count;
                    continue;
                }

                //This uses is okay because modifying it later will modify the structure this points to
                ScriptLine scriptLine = new ScriptLine(scriptName, uses, lineNumber);
                
                string lineTrimmedCondition = line;
                if (line.StartsWith("if")) {
                    Action LackingArgs = () => {
                        CompileError(p, scriptName, lineNumber, "If statement \"" + line.EscapeCurlyBraces() + "\" does not have enough arguments.");
                    };

                    string[] ifBits = line.SplitSpaces();
                    if (ifBits.Length < 3) { LackingArgs(); return false; }
                    string logic = ifBits[0];
                    string type = ifBits[1];

                    if (logic == "ifnot") {
                        scriptLine.conditionLogic = ScriptLine.ConditionLogic.IfNot;
                    } else if (logic == "if") {
                        scriptLine.conditionLogic = ScriptLine.ConditionLogic.If;
                    } else {
                        CompileError(p, scriptName, lineNumber, "Logic \"" + logic.EscapeCurlyBraces() + "\" is not recognized.");
                        return false;
                    }

                    if (type == "item") {
                        //[if]0 [item]1 [SKULL_COIN]2 [msg you have skull]3
                        scriptLine.conditionType = ScriptLine.ConditionType.Item;
                        string[] ugh = line.SplitSpaces(4);
                        if (ugh.Length < 4) { LackingArgs(); return false; }
                        scriptLine.conditionArgs = ugh[2];
                        lineTrimmedCondition = ugh[3];
                    } else if (type == "label") {
                        //[if]0 [label]1 [#specialAction]2 [msg The label #specialAction exists]3
                        scriptLine.conditionType = ScriptLine.ConditionType.Label;
                        string[] ugh = line.SplitSpaces(4);
                        if (ugh.Length < 4) { LackingArgs(); return false; }
                        scriptLine.conditionArgs = ugh[2];
                        lineTrimmedCondition = ugh[3];
                    } else {
                        //[if]0 [talkedWitch]1 [msg i dont like you]2
                        scriptLine.conditionType = ScriptLine.ConditionType.Val;
                        string[] ugh = line.SplitSpaces(3);
                        scriptLine.conditionArgs = ugh[1];
                        lineTrimmedCondition = ugh[2];
                    }
                }
                
                if (line.StartsWith("else ")) {
                    //[else]0 [msg i dont know you]1
                    scriptLine.conditionLogic = ScriptLine.ConditionLogic.Else;
                    string[] ugh = line.SplitSpaces(2);
                    lineTrimmedCondition = ugh[1];
                }

                string actionType = lineTrimmedCondition.Split(new char[] { ' ' })[0];
                scriptLine.actionType = ScriptActions.GetAction(actionType);
                if (scriptLine.actionType == null) {
                    CompileError(p, scriptName, lineNumber, "There is no script Action named \"" + actionType.EscapeCurlyBraces() + "&c\".");
                    return false;
                }

                if (lineTrimmedCondition.Split(new char[] { ' ' }).Length > 1) {
                    scriptLine.actionArgs = lineTrimmedCondition.SplitSpaces(2)[1];

                    //p.Message(scriptLine.actionType + " " + scriptLine.actionArgs);
                } else {
                    //p.Message(scriptLine.actionType + ".");
                }

                actions.Add(scriptLine);

            }
            return true;
        }
        static void CompileError(Player p, string scriptName, int lineNumber, string message, params object[] args) {
            p.Message("&cError compiling script {0} on line {1}:", scriptName, lineNumber);
            p.Message("&c" + message, args);
        }

        public static void Update(Player p, string scriptName, byte[] data) {
            lock (locker) {
                try {
                    File.WriteAllBytes(FullPath(scriptName), data);
                } catch (IOException e) {
                    p.Message("Problem while uploading script: ({0})", e.Message);
                    return;
                }
                p.Message("Done! Uploaded %f" + scriptName + "%S.");
            }
        }
        public static void OnLevelRenamed(string srcMap, string dstMap) {
            string srcPath = PATH_OS + srcMap + EXT;
            string dstPath = PATH_OS + dstMap + EXT;
            if (!File.Exists(srcPath)) { return; }
            File.Move(srcPath, dstPath);
        }
        public static void OnLevelUnload(Level level, ref bool cancel) {
            if (!IsOs(level)) { return; } //only care about OS maps

            bool removed;
            lock (locker) { removed = loadedScripts.Remove(OS_PREFIX + level.name); }
            if (removed) { Logger.Log(LogType.BackgroundActivity, "Unloaded OS map script {0}", level.name); }
        }
        public static void OnPlayerCommand(Player p, string cmd, string message, CommandData data) {
            string calledLabel;
            bool async;
            if (cmd.CaselessEq("input") || cmd.CaselessEq("in")) {
                calledLabel = ScriptRunner.INPUT_LABEL; async = false;
            } else if (cmd.CaselessEq("inputAsync")) {
                calledLabel = ScriptRunner.ASYNC_LABEL; async = true;
            } else { return; }

            string scriptCmdName;
            string scriptName = p.level.name;
            bool isOS;
            if (IsOs(p.level)) { //assume os script
                scriptCmdName = Core.osRunscriptCmd.name;
                scriptName = OS_PREFIX + scriptName;
                isOS = true;
            } else {
                scriptCmdName = Core.runscriptCmd.name;
                scriptName = p.level.GetExtraPropString(Core.inputProp, p.level.name);
                isOS = false;
            }

            if (!File.Exists(FullPath(scriptName))) {
                //This message can't show up anymore because we need to let Cmdinput run for old maps if this event doesn't trigger anything
                //p.Message("%T/Input &Sis not used in {0}.", p.level.name);

                //don't want to show "unknown command" message
                if (async) { p.cancelcommand = true; }
                return;
            }

            string[] runArgs = message.SplitSpaces(2);
            string runArg1 = runArgs[0];
            string runArg2 = runArgs.Length > 1 ? runArgs[1] : "";
            runArg1 = runArg1.Replace(" ", "_");
            runArg2 = runArg2.Replace(" ", "_");
            string args = calledLabel + "|" + runArg1 + "|" + runArg2;
            if (!isOS) { args = scriptName + " " + args; } //if not OS, add possibly custom script name to command args
            if (async) { args = args + " repeatable"; }

            data.Context = CommandContext.MessageBlock;
            p.HandleCommand(scriptCmdName, args, data);

            // this must be placed after HandleCommand because it runs GetCommand which sets p.cancelcommand back to true
            p.cancelcommand = true;
        }

        public static bool IsOs(Level level) { return level.name.Contains("+"); }

        /// <summary>
        /// Used to instantiate a new script in CompileScript
        /// </summary>
        private Script(string name) {
            this.name = name;
            compileDate = DateTime.UtcNow;
        }
        /// <summary>
        /// Simple Script constructor to initialise from code.
        /// Exceptions: ArgumentException will be thrown if a compilation error occurs.
        /// The error should be displayed to the player.
        /// </summary>
        public Script(Player p, string name, string[] contents) : this (name) {
            includedPaths = new List<string>();
            if (!AddFile(p, this.name, contents)) throw new ArgumentException();
            includedPaths = null;
        }
        public readonly string name;
        private DateTime compileDate;
        private Dictionary<string, int> labels = new Dictionary<string, int>();
        public bool HasLabel(string label) { return labels.ContainsKey(label); }
        public bool GetLabel(string label, out int actionIndex) { return labels.TryGetValue(label, out actionIndex); }

        public List<ScriptLine> actions = new List<ScriptLine>();

        static bool FromOsFolder(string scriptName) { return scriptName.StartsWith(OS_PREFIX); }
        /// <summary>
        /// Acts as include guard. Should probably make a compiler class to throw this away automatically... TOO BAD!
        /// </summary>
        List<string> includedPaths;
        static bool CanInclude(Player p, string thisName, string includeName, int lineNumber, string[] lines) {
            //staff scripts can include any script
            if (!FromOsFolder(thisName)) { return true; }
            const string ALLOW_INCLUDE = Uses.PREFIX + Uses.ALLOW_INCLUDE;
            foreach (string line in lines) {
                if (line == ALLOW_INCLUDE) { return true; }
            }
            CompileError(p, thisName, lineNumber, "Os scripts may only include script {0} if it has \"{1}\"", includeName, ALLOW_INCLUDE);
            return false;
        }

        public class Uses {
            public const string PREFIX = "using ";

            public static readonly string[] Documentation = new string[] {
                "Top level statements are like option toggles for the entire script.",
                "    To activate any given statement, write it *once* somewhere in your script (at the top is standard practice).",
                "    If you do not write them, they will not be activated (false) by default.",
                "",
                "\"using\" statements:",
                "-   using "+CEF,
                "        This allows you to send cef commands to the user through the msg Action. These are normally disallowed because",
                "        Youtube, which people have historically used for cef soundtracks, is very unreliable now and will give a poor user experience.",
                "-   using "+QUIT_RESETS_RUNARGS,
                "        This makes it so that whenever script runs a \"quit\" action, all runArgs (except 0) will be reset.",
                "-   using "+ALLOW_INCLUDE,
                "        Allows this script's contents to be included in another script.",
                "-   using "+LOCAL_PACKAGES,
                "        Makes packages that are prefixed with \""+LOCAL_PACKAGES_PREFIX+"\" treated as local packages",
                "        Local packages are unique to every individual instance of script which is running.",
                "        They always start with blank values and other scripts which are running at the same time cannot interfere with them.",
                "        Local packages also count newthreads as being separate script instances, so they will not carry over when using newthread action.",
                "        Note that local packages are a unique category when using "+new ScriptActions.ResetData().name+" Action.",
                "-   using "+NO_RUNARG_UNDERSCORE_CONVERSION,
                "        Politely informs the script not to convert underscores to spaces when using runArgs within the script.",
                "        However, the conversion will always still occur to any initial runArgs provided to the script command.",
                "",
                "\"include\" statement:",
                "-   include [scriptname]",
                "        This is similar to C \"#include\".",
                "        All of the contents of [scriptname] will be copy-pasted into your script when it is compiled.",
                "        For example:",
                "-           include libs/advlib",
                "            This is useful because it allows you to use other scripts as a library of reuseable functions.",
                "            In this example, you'd now be able to call advlib's \"#Text.print\" label from within your script.",
                "            (docs relating to libs can be found here: "+Core.LibDocsURL+")",
                "        To include a script from an OS map, use the map named prefixed with \"os/\".",
                "        For example:",
                "-           include os/goodlyay+24",
                "        It should be noted that any Actions that run from an included script will",
                "        respect the \"using\" statements of the script they originally came from."
            };

            

            const string CEF = "cef";
            const string QUIT_RESETS_RUNARGS = "quit_resets_runargs";
            public const string LOCAL_PACKAGES_OLD = "l-packages";
            public const string LOCAL_PACKAGES = "local_packages";

            public bool cef;
            public bool quitResetsRunArgs;
            public bool local_packages;
            public bool local_packages_old;
            public bool convertRunArgUnderscores = true;

            public const string ALLOW_INCLUDE = "allow_include";
            public const string LOCAL_PACKAGES_PREFIX_OLD = "l-";
            public const string LOCAL_PACKAGES_PREFIX = "l_";

            public const string NO_RUNARG_UNDERSCORE_CONVERSION = "no_runarg_underscore_conversion";
            public bool ReadLine(string line) {
                if (!line.StartsWith(PREFIX)) { return false; }
                line = line.Substring(PREFIX.Length);

                if (line == CEF) { cef = true; }
                else if (line == QUIT_RESETS_RUNARGS)             { quitResetsRunArgs        = true; }
                else if (line == LOCAL_PACKAGES_OLD)              { local_packages_old       = true; }
                else if (line == LOCAL_PACKAGES    )              { local_packages           = true; }
                else if (line == NO_RUNARG_UNDERSCORE_CONVERSION) { convertRunArgUnderscores = false; }

                return true;
            }
        }

    }

    public class ScriptLine {
        public ScriptLine(string scriptName, Script.Uses uses, int lineNumber) {
            this.scriptName = scriptName;
            this.uses = uses;
            this.lineNumber = lineNumber;
        }
        public readonly string scriptName;
        public readonly Script.Uses uses;
        public readonly int lineNumber;

        public ScriptActions.ScriptAction actionType = null;
        public string actionArgs = "";

        public enum ConditionLogic { None, If, IfNot, Else }
        public enum ConditionType { Invalid, Item, Val, Label }

        public ConditionLogic conditionLogic = ConditionLogic.None;
        public ConditionType conditionType = ConditionType.Invalid;

        public string conditionArgs = "";
    }



    public class RunnerPerms {
        /// <summary>
        /// Permission to read and write saved packages
        /// </summary>
        public enum Save { NoPermission, ScriptOnly, OsScriptGroup, Global }
        static Save[] EnumMembers;
        static string validSaveTypes { get { return String.Format("&HValid types: &T{0}", EnumMembers.Join((m) => m.ToString(), "&H, &T")); } }

        const string saveProp = "save_player_script_data";
        static string[] savePropDesc;
        public static void Load(string pluginName) {
            EnumMembers = (Save[])Enum.GetValues(typeof(Save));

            savePropDesc = new string[] {
                String.Format("[type]"),
                validSaveTypes,
                "Determines permissions for saved data in an os script.",
                "&TScriptOnly&H targets saved data for this os map's script.",
                "&TOsScriptGroup&H targets saved data of any script that",
                "is owned by this personal realm owner.",
            };

            ExtraLevelProps.ExtraLevelProps.Register(pluginName, saveProp, LevelPermission.Operator, savePropDesc,
                OnPropChanging, DisplayProp);
        }
        public static void Unload() {
            ExtraLevelProps.ExtraLevelProps.Unregister(saveProp);
        }
        static void OnPropChanging(Player p, Level level, ref string value, ref bool cancel) {
            if (String.IsNullOrEmpty(value)) {
                p.Message("&WYou must specify a valid permission type.");
                p.Message(validSaveTypes);
                cancel = true;
                return;
            }
            int matches;
            Save save = Matcher.Find(p, value, out matches, EnumMembers, null, (m) => m.ToString(), "save permissions");
            if (matches != 1) {
                cancel = true;
                p.Message(validSaveTypes);
                return;
            }
            value = save.ToString();
            if (save == Save.NoPermission) value = "";
        }
        static string DisplayProp(Player p, Level level, string value) {
            return "&b"+FromData(value).ToString();
        }
        static Save FromData(string data) {
            if (data == null) return Save.NoPermission;
            //Prop used to be true/false so we must account for this when reading the property
            try {
                //Returns true if "true";
                //false if "false" or null;
                //throws FormatException if neither of the above
                bool oldProp = Convert.ToBoolean(data);

                //atp we know the value is formatted like the old prop as Convert.ToBoolean has not thrown
                return oldProp ? Save.ScriptOnly : Save.NoPermission;
            } catch (FormatException) { }

            //atp Convert has thrown so we can assume it's the new enum

            Save prop;
            if (!Enum.TryParse(data, out prop)) { return Save.NoPermission; }
            return prop;
        }

        const int actionsNormal = 61360;
        const int actionsMax = actionsNormal * 4;
        const int recursiveThreadLimitNormal = 10;
        const int recursiveThreadLimitMax = recursiveThreadLimitNormal * 2;

        public static RunnerPerms Staff = new RunnerPerms(Save.Global, true, true, true);

        public readonly Save save;
        /// <summary>
        /// Has the ability to save packages in any capacity (Self, within os group, or global)
        /// </summary>
        public bool canSaveAny { get { return save != Save.NoPermission; } }
        /// <summary>
        /// This script reads/writes items in /stuff (GLOBAL)
        /// </summary>
        public bool usesSlashStuff { get { return save == Save.Global; } }
        /// <summary>
        /// This script reads/writes items in /items (INTRA-SCRIPT)
        /// </summary>
        public bool usesSlashItems { get { return !usesSlashStuff; } }
        public readonly bool staffPermission;
        public readonly bool canRunMessageBlockRestricted;
        public readonly bool canGiveAwards;
        public readonly int actionLimit;
        public readonly int recursiveThreadLimit;
        public readonly int newThreadLimit;
        public readonly bool multiPlayer;

        const int newThreadLimitNormal = 16;
        const int newThreadLimitMax = 64;


        public RunnerPerms(Save save, bool runAsNobody, bool canRunMessageBlockRestricted, bool canGiveAwards) {
            this.save = save;
            this.staffPermission = runAsNobody;
            this.canRunMessageBlockRestricted = canRunMessageBlockRestricted;
            this.canGiveAwards = canGiveAwards;

            actionLimit = staffPermission ? actionsMax : actionsNormal;
            recursiveThreadLimit = staffPermission ? recursiveThreadLimitMax : recursiveThreadLimitNormal;
            newThreadLimit = staffPermission ? newThreadLimitMax : newThreadLimitNormal;

            //Ehhhhh ?? ?
            //multiPlayer = lvl.GetExtraPropBool(Core.multiPlayerProp);
        }
        /// <summary>
        /// Generates the appropriate non-staff permissions for the given level. E.g. may allow saving via extra level prop
        /// </summary>
        public RunnerPerms(Level lvl) {
            save = FromData(lvl.GetExtraPropString(saveProp, null));

            actionLimit = staffPermission ? actionsMax : actionsNormal;
            recursiveThreadLimit = staffPermission ? recursiveThreadLimitMax : recursiveThreadLimitNormal;
            newThreadLimit = staffPermission ? newThreadLimitMax : newThreadLimitNormal;

            multiPlayer = lvl.GetExtraPropBool(Core.multiPlayerProp);
        }
    }

    //Fields
    public partial class ScriptRunner {

        public static char[] pipeChar = new char[] { '|' };

        const CpeMessageType bot1 = CpeMessageType.BottomRight3;
        const CpeMessageType bot2 = CpeMessageType.BottomRight2;
        const CpeMessageType bot3 = CpeMessageType.BottomRight1;
        const CpeMessageType top1 = CpeMessageType.Status1;
        const CpeMessageType top2 = CpeMessageType.Status2;
        const CpeMessageType top3 = CpeMessageType.Status3;

        public static PersistentMessagePriority CpeMessagePriority = PersistentMessagePriority.High;

        public const string CPE_ANNOUNCE_NAMES = "announce, bigannounce, smallannounce";
        public const string CPE_FIELD_NAMES = "top1, top2, top3, bot1, bot2, bot3, " + CPE_ANNOUNCE_NAMES;
        /// <summary>
        /// Returns CpeMessageType.Normal if an unknown type is passed
        /// </summary>
        public static CpeMessageType GetCpeMessageType(string type) {
            if (type == "bot1") { return bot1; }
            if (type == "bot2") { return bot2; }
            if (type == "bot3") { return bot3; }
            if (type == "top1") { return top1; }
            if (type == "top2") { return top2; }
            if (type == "top3") { return top3; }
            if (type == "announce") { return CpeMessageType.Announcement; }
            if (type == "bigannounce") { return CpeMessageType.BigAnnouncement; }
            if (type == "smallannounce") { return CpeMessageType.SmallAnnouncement; }
            return CpeMessageType.Normal;
        }

        public readonly Script script;
        public readonly ScriptData scriptData;

        public readonly Player p;
        public readonly Level startingLevel;
        public readonly string startLabel;
        public readonly RunnerPerms perms = null;
        public readonly bool repeatable;
        public readonly CommandData cmdData;
        public readonly TriggerContext ctx = null;

        /// <summary>
        /// startLabel may differ from this if this script was spawned via newthread action
        /// </summary>
        public string originalStartLabel;

        public string thisBool;

        public bool allowMBrepeat;
        public readonly object delayThread = new object();

        public bool noDelay = false;

        public int actionIndex;
        public List<int> comebackToIndex = new List<int>();
        public List<Thread> newthreads = new List<Thread>();

        Dictionary<string, string> localPackages = new Dictionary<string, string>();
        public void ClearLocalPackages(string matcher) {
            localPackages.Clear(matcher);
        }

        public void ResetActionCounter() { actionCounter = 0; }
        public int actionCounter { get; private set; }
        int newThreadNestLevel;

        public static bool isCefMessage(string message) { return message.StartsWith("cef "); }
        public bool hasCef { get; private set; }
        public bool hasMobile { get; private set; }
        public bool hasWebclient { get; private set; }

        public int amountOfCharsInLastMessage = 0;
        /// <summary>
        /// Should never be null
        /// </summary>
        public List<string> runArgs;

        bool _cancelled;
        public bool cancelled {
            get {
                //If running on exit from a staff script, never cancel
                if (perms.staffPermission && originalStartLabel == LABEL_ON_EXIT) { return false; }
                
                //otherwise always cancel if disconnected
                if (p.Socket.Disconnected) { return true; }
                
                return _cancelled || startingLevel.name != p.level.name.ToLower(); 
            }
            set {
                if (value != true) { throw new System.ArgumentException("cancelled can only be set to true"); }
                _cancelled = value;
                //p.Message("%eScript note: Script {0} {1} cancelled due to switching maps.", scriptName, startLabel);
            }
        }


    }
    //Misc functions
    public partial class ScriptRunner {

        static Random rnd = new Random();
        static readonly object rndLocker = new object();
        public static int RandomRange(int inclusiveMin, int inclusiveMax) {
            lock (rndLocker) { return rnd.Next(inclusiveMin, inclusiveMax + 1); }
        }
        public static double RandomRangeDouble(double min, double max) {
            lock (rndLocker) { return (rnd.NextDouble() * (max - min) + min); }
        }
        public static string RandomEntry(string[] entries) {
            lock (rndLocker) { return entries[rnd.Next(entries.Length)]; }
        }


        public bool ValidateCommand(out Command cmd) {
            cmd = null;
            Command.Search(ref cmdName, ref cmdArgs);
            if (!perms.staffPermission &&
                (cmdName.CaselessEq("runscript") ||
                cmdName.CaselessEq(Core.runscriptCmd.name) ||
                cmdName.CaselessEq(Core.osRunscriptCmd.name))) {
                Error("Command \"{0}\" is blacklisted from being used in scripts.", cmdName);
                return false;
            }
            cmd = Command.Find(cmdName);
            if (cmd == null) {
                Error("Could not find command \"{0}\"", cmdName);
                return false;
            }
            return true;
        }
        
        /// <summary>
        /// Gets the default MB CommandData for running scripts. MBCoords will be 0 0 0
        /// </summary>
        /// <returns></returns>
        static CommandData CommandData() {
            CommandData data = default(CommandData);
            data.Context = CommandContext.MessageBlock;
            return data;
        }
        /// <summary>
        /// Gets the command data with the correct rank permission based on current runnerperms
        /// </summary>
        /// <returns></returns>
        CommandData GetCommandData() {
            CommandData data = CommandData();
            data.Rank = perms.staffPermission ? p.group.Permission : LevelPermission.Guest;
            data.MBCoords = this.cmdData.MBCoords;
            return data;
        }
        public bool CheckCommandPerms(Command cmd) {
            CommandData data = GetCommandData();
            if (!perms.canRunMessageBlockRestricted && cmd.MessageBlockRestricted) {
                Error("\"{0}\" cannot be used in message blocks.", cmd.name);
                p.Message("Therefore, it cannot be ran in a script.");
                return false;
            }
            CommandPerms commandPerms = CommandPerms.Find(cmd.name);
            if (!commandPerms.UsableBy(data.Rank)) {
                Error("This script can only run commands with a permission of {0} or lower.", data.Rank);
                p.Message("Therefore, \"{0}\" cannot be ran.", cmd.name);
                return false;
            }
            return true;
        }
        public void DoCmdNoPermChecks(Command cmd, string args) {
            try {
                cmd.Use(p, args, GetCommandData());
            } catch (Exception ex) {
                //Logger.LogError(ex);
                Error("An error occurred when running command {0} with args \"{1}\": &S{2}", cmd.name, args, ex.Message);
            }
        }
        public void DoCmd(Command cmd, string args) {
            if (CheckCommandPerms(cmd)) {
                DoCmdNoPermChecks(cmd, args);
            }
        }
        public void DoNewThreadRunScript(ScriptRunner scriptRunner) {
            scriptRunner.originalStartLabel = this.startLabel;
            Thread thread = new Thread(
                    () => {
                        try {
                            scriptRunner._Run(newThreadNestLevel + 1);
                        } catch (Exception ex) {
                            Logger.LogError(ex);
                            Error("An error occurred and newthread {0} could not be executed.", scriptRunner.startLabel);
                        }
                    }
                );
            thread.Name = "MCG_RunscriptNewThread";
            thread.IsBackground = true;
            thread.Start();
            newthreads.Add(thread);
        }
        static bool GetBoolResultFromIntCompare(double doubleValue, string condition, double doubleValueCompared, out bool scriptError) {
            scriptError = false;
            if (condition == "=") { return doubleValue == doubleValueCompared; }
            if (condition == "!=") { return doubleValue != doubleValueCompared; }
            if (condition == "<") { return doubleValue < doubleValueCompared; }
            if (condition == "<=") { return doubleValue <= doubleValueCompared; }
            if (condition == ">") { return doubleValue > doubleValueCompared; }
            if (condition == ">=") { return doubleValue >= doubleValueCompared; }
            scriptError = true;
            return false;
        }
        // Used in OnPlayerMove when player is forced to stare
        public static void LookAtCoords(Player p, Vec3S32 coords) {
            //we want to calculate difference between player's (eye position)
            //and block's position to use in GetYawPitch

            //convert block coords to player units
            coords *= 32;
            //center of the block
            coords += new Vec3S32(16, 16, 16);

            int dx = coords.X - p.Pos.X;
            int dy = coords.Y - (p.Pos.Y - Entities.CharacterHeight + ModelInfo.CalcEyeHeight(p));
            int dz = coords.Z - p.Pos.Z;
            Vec3F32 dir = new Vec3F32(dx, dy, dz);
            dir = Vec3F32.Normalise(dir);

            byte yaw, pitch;
            DirUtils.GetYawPitch(dir, out yaw, out pitch);
            byte[] packet = new byte[4];
            packet[0] = Opcode.OrientationUpdate; packet[1] = Entities.SelfID; packet[2] = yaw; packet[3] = pitch;
            p.Send(packet);
        }

        /// <summary>
        /// Takes merged string like #fbrulesBot|Alice|mellow_mood and splits it into string label List runArgs, which is null if no runArgs were specified.
        /// If convertUnderscores is true, turns runArg underscores into spaces.
        /// </summary>
        internal static void UnsplitLabelAndRunArgs(string merged, out string label, out List<string> runArgs, bool convertUnderscores) {
            string[] bleh = merged.Split('|');
            label = bleh[0];
            if (bleh.Length == 1) {
                runArgs = null;
                return;
            }
            runArgs = new List<string>();
            for (int i = 1; i < bleh.Length; i++) { runArgs.Add(bleh[i]); }

            if (convertUnderscores) {
                for (int i = 0; i < runArgs.Count; i++) {
                    runArgs[i] = runArgs[i].Replace("_", " ");
                }
            }
        }

        public void DoReply(bool notifyPlayer) {
            if (cmdName.CaselessEq("clear")) { scriptData.ResetReplies(); return; }
            //reply 1|You: Sure thing.|#replyYes
            //reply 2|You: No thanks.|#replyNo
            //reply 3|You: Can you elaborate?|#replyElaborate
            string[] replyBits = args.Split(ScriptRunner.pipeChar, 3);
            if (replyBits.Length < 3) { Error("Not enough arguments to setup a reply: \"" + args + "\"."); return; }
            int replyNum = -1;
            if (!CommandParser.GetInt(p, replyBits[0], "Script setup reply number", ref replyNum, 1, CmdReplyTwo.maxReplyCount)) { ErrorAbove(); return; }
            string replyMessage = replyBits[1];

            string labelName;
            List<string> runArgs;
            UnsplitLabelAndRunArgs(replyBits[2], out labelName, out runArgs, curLine.uses.convertRunArgUnderscores);

            //replyNum is from 1-6 but replies is indexed from 0-5
            scriptData.replies[replyNum - 1] = new ReplyData(script.name, labelName, runArgs, perms, notifyPlayer);

            CpeMessageType type = CmdReplyTwo.GetReplyMessageType(replyNum);
            p.SendCpeMessage(type, "%f[" + replyNum + "] " + replyMessage, CmdReplyTwo.replyPriority);
        }

        public static bool IsQuoted(string input) {
            return input.StartsWith("\"") && input.EndsWith("\"");
        }
        public static string EscapeQuotes(string input) {
            if (!IsQuoted(input)) { return input; }
            return input.Substring(1, input.Length - 2);
        }

    }
    //Main body
    public partial class ScriptRunner {


        /// <summary>
        /// Ensure that when two scripts are ran at exactly the same time that should lock each other out, a lockout actually occurs
        /// </summary>
        static readonly object thisBoolLocker = new object();

        public const string INPUT_LABEL = "#input";
        public const string ASYNC_LABEL = "#inputAsync";
        const string LABEL_ON_EXIT = "#onExit";
        const string LABEL_ON_JOIN = "#onJoin";
        const string ACCESS_CONTROL = "#accessControl";
        readonly static string[] silentLabels = { LABEL_ON_EXIT, LABEL_ON_JOIN, ACCESS_CONTROL };


        /// <summary>
        /// Returns a new script runner which you can run using .Run or .RunOnNewThread
        /// </summary>
        public ScriptRunner(Player p, Level level, object scriptNameOrInstance, string startLabel, RunnerPerms perms, bool repeatable, CommandData data, List<string> runArgs, TriggerContext ctx = null) {

            Script script = null;
            if (scriptNameOrInstance is string) {
                script = Script.Get(p, (string)scriptNameOrInstance);
            } else if (scriptNameOrInstance is Script) {
                script = (Script)scriptNameOrInstance;
            }

            this.script = script;
            this.p = p;
            this.scriptData = Core.GetScriptData(p);
            this.startingLevel = level;
            this.perms = perms;
            this.repeatable = repeatable;
            this.cmdData = data;

            if (runArgs == null) {
                runArgs = new List<string>();
            }
            this.runArgs = runArgs;
            this.ctx = ctx;

            this.originalStartLabel = startLabel;
            this.startLabel = startLabel;
            this.thisBool = this.script == null ? null : "RunningScript" + this.script.name + startLabel;
        }

        /// <summary>
        /// Runs script single-threaded, potentially failing if thisBool is currently active or if script is null
        /// </summary>
        public void Run() {
            if (script == null) return;

            string thisBool;
            lock (thisBoolLocker) {
                thisBool = "RunningScript" + script.name + originalStartLabel;
                if (!repeatable && p.Extras.GetBoolean(thisBool)) {
                    //Core.MsgDev("can't repeat script {0} while running ({1}) ({2})", script.name, thisBool, this.thisBool);
                    return;
                }
                if (!repeatable) p.Extras[thisBool] = true;
            }

            try {
                _Run();
            } finally {
                if (!repeatable) p.Extras[thisBool] = false;
            }
        }
        public void RunOnNewThread() {
            if (script == null) return;

            Thread thread = new Thread(
                    () => {
                        try {
                            Run();
                        } catch (Exception ex) {
                            Logger.LogError(ex);
                            p.Message("&WAn error occurred: {0}", ex.Message);
                        }
                    }
                );
            thread.Name = "MCG_RunscriptThread";
            thread.IsBackground = true;
            thread.Start();
        }
        public void RunSynchronously(object locker) {
            noDelay = true;
            lock (locker) {
                Run();
            }
        }

        /// <summary>
        /// Tries to run #accessControl, single-threaded. Returns true if access was denied.
        /// </summary>
        public static bool RunAccessControl(Player p, string levelName) {
            string filePath = Script.FullPath(levelName);
            if (!File.Exists(filePath)) { return false; }

            ScriptData scriptData = Core.GetScriptData(p);
            scriptData.SetString("denyAccess", "", RunnerPerms.Staff, levelName); //will not throw as package is not saved

            new ScriptRunner(p, p.level, levelName, ACCESS_CONTROL, RunnerPerms.Staff, false, CommandData(), null).Run();

            return scriptData.GetString("denyAccess", RunnerPerms.Staff, levelName).CaselessEq("true"); //will not throw as package is not saved
        }
        /// <summary>
        /// Tries to run #onExit for the given level, single-threaded
        /// </summary>
        public static void RunOnExit(Player p, Level level) {
            string scriptName = level.GetExtraPropString(Core.inputProp, level.name);
            string filePath = Script.FullPath(scriptName);
            if (!File.Exists(filePath)) {
                return;
            }

            new ScriptRunner(p, level, scriptName, LABEL_ON_EXIT, RunnerPerms.Staff, false, CommandData(), null).Run();

            //Single-threaded because we need this to finish before the script variables get reset when player spawning is called
        }
        /// <summary>
        /// Tries to run #onJoin for the given level on a new thread
        /// </summary>
        public static void RunOnJoin(Player p, Level level) {
            string filepath;
            string scriptName;
            RunnerPerms perms;

            if (Script.IsOs(level)) {
                scriptName = Script.OS_PREFIX + level.name;
                perms = new RunnerPerms(level);
            } else {
                scriptName = level.name;
                perms = RunnerPerms.Staff;
            }
            filepath = Script.FullPath(scriptName);
            if (!File.Exists(filepath)) { return; }

            //Run on new thread to prevent "lagging" the player from script actions/delays.
            new ScriptRunner(p, level, scriptName, LABEL_ON_JOIN, perms, false, CommandData(), null).RunOnNewThread();
        }
        
        void CheckClientName() {
            if (p.Session.appName == null) return;

            if (p.Session.appName.Contains(" cef")) {
                hasCef = true;
            }
            if ((p.Session.appName.CaselessContains("mobile") || p.Session.appName.CaselessContains("android"))) {
                hasMobile = true;
            }
            if (p.Session.appName.CaselessContains("web")) {
                hasWebclient = true;
            }
        }

        /// <summary>
        /// Runs the script without checking if script is null and without setting/checking thisBool
        /// </summary>
        void _Run(int newThreadNestLevel = 1) {
            actionCounter = 0;
            this.newThreadNestLevel = newThreadNestLevel;

            if (newThreadNestLevel > perms.recursiveThreadLimit) {
                p.Message("&cScript error: You cannot call a newthread from another newthread more than {0} times in a row.", perms.recursiveThreadLimit);
                return;
            }
            if (!script.GetLabel(startLabel, out actionIndex)) {
                if (startLabel == INPUT_LABEL) {
                    p.Message("%T/Input &Sis not used in {0}.", p.level.name);
                    return;
                }

                if (silentLabels.Contains(startLabel)) { return; }
                //Searches list of special labels to determine if 'unknown starting label' should be displayed or not.
                p.Message("&cScript error: unknown starting label \"" + startLabel + "\".");
                p.Message(CmdScript.labelHelp);
                return;
            }


            if (script.actions[actionIndex].uses.local_packages_old) {
                p.Message("&cScript error: The using statement \"{0}\" is no longer supported. " +
                    "Please update it to \"{1}\" and change the prefix of local packages from {2} to {3}.",
                    Script.Uses.LOCAL_PACKAGES_OLD, Script.Uses.LOCAL_PACKAGES, Script.Uses.LOCAL_PACKAGES_PREFIX_OLD, Script.Uses.LOCAL_PACKAGES_PREFIX
                    );
                return;
            }


            scriptData.AddActiveScript(this);

            CheckClientName();

            SetString("msgdelaymultiplier", "50");

            if (scriptData.debugging) {
                p.Message("&lDebug: &6starting {0} at {1}", script.name, startLabel);
            }

            ScriptLine lastLine;

            while (actionIndex < script.actions.Count) {

                if (cancelled) {
                    scriptData.RemoveActiveScript(this);
                    return;
                }

                lastLine = script.actions[actionIndex];

                //RunScriptLines increments actionIndex, but it may also modify it (goto, call, quit)
                RunScriptLine(script.actions[actionIndex]);

                //we need to make sure scriptActions is still in range, because quit from RunScriptLine sets the index to scriptActions.Count
                if (actionIndex < script.actions.Count) {
                    //if the last action was Reply and this action isn't, that means we're done setting up replies for now and should show the text of how to reply.
                    if (
                        lastLine.actionType != null &&
                        lastLine.actionType.GetType() == typeof(ScriptActions.Reply) &&
                        script.actions[actionIndex].actionType.GetType() != typeof(ScriptActions.Reply)

                        ) {
                        //only tell if it's not being cleared
                        if (!lastLine.actionArgs.CaselessEq("clear")) { CmdReplyTwo.SetUpDone(p); }
                    }
                }

                actionCounter++;
                if (actionCounter > perms.actionLimit) {
                    Error("Over {0} actions have been performed! Assuming endless loop and aborting.", perms.actionLimit);
                    break;
                }
            }

            scriptData.RemoveActiveScript(this);
            //p.Message("Script finished after performing {0} actions.", actionCounter);

        }

        bool lastConditionFailed = false;
        bool ShouldDoLine(ScriptLine line) {
            if (line.conditionLogic == ScriptLine.ConditionLogic.None) { return true; }

            string parsedConditionArgs = ParseMessage(line.conditionArgs);
            bool doAction = false;

            //handle else
            if (line.conditionLogic == ScriptLine.ConditionLogic.Else) {
                doAction = lastConditionFailed;
                goto end;
            }

            //handle item
            if (line.conditionType == ScriptLine.ConditionType.Item) {
                doAction = scriptData.HasItem(parsedConditionArgs, perms);
                goto end;
            }
            //handle label
            if (line.conditionType == ScriptLine.ConditionType.Label) {
                //Allow labels to be passed with runargs, just ignore the runargs
                string labelTrimmedRunArgs = parsedConditionArgs.Split(pipeChar)[0];
                doAction = script.HasLabel(labelTrimmedRunArgs);
                goto end;
            }


            string[] ifBits = parsedConditionArgs.Split(pipeChar);
            string packageName = ifBits[0];


            //handle bool
            if (ifBits.Length == 1) {
                if (GetString(packageName).CaselessEq("true")) { doAction = true; }
                goto end;
            }

            if (ifBits.Length != 3) {
                Error("\"" + parsedConditionArgs + "\" is not a valid if statement.");
                p.Message("If statement only accepts 1 argument or 3 arguments separated by |.");
                return false;
            }
            string equality = ifBits[1];
            string comparedToArg = ifBits[2];

            bool comparingLiteral = false;
            if (IsQuoted(comparedToArg)) { comparingLiteral = true; goto handleString; }

            //handle double
            double packagedoubleValue;
            double doubleValueCompared;
            if (GetDouble(packageName, out packagedoubleValue) && GetDoubleRawOrVal(comparedToArg, out doubleValueCompared)) {
                bool scriptError;
                doAction = GetBoolResultFromIntCompare(packagedoubleValue, equality, doubleValueCompared, out scriptError);
                if (scriptError) { Error("Invalid number comparison equality \"" + equality + "\"."); return false; }
                goto end;
            }


        handleString:
            string packageLiteral = GetString(packageName);
            string comparedToLiteral;
            if (comparingLiteral) { comparedToLiteral = EscapeQuotes(comparedToArg); } else { comparedToLiteral = GetString(comparedToArg); }

            if (equality == "=") {
                doAction = packageLiteral.CaselessEq(comparedToLiteral);
                goto end;
            } else if (equality == "has") {
                doAction = packageLiteral.CaselessContains(comparedToLiteral);
                goto end;
            } else {
                Error(
                    "You tried to use \"{0}\" to compare {1} to {2}, but both values \"{3}\", \"{4}\" must be numbers to do that.",
                    equality, packageName, comparedToArg, ScriptActions.Show.EscapeColorCodes(packageLiteral, "&S"), ScriptActions.Show.EscapeColorCodes(comparedToLiteral, "&S")
                    );
                return false;
            }


        end:
            if (line.conditionLogic == ScriptLine.ConditionLogic.IfNot) { doAction = !doAction; }
            return doAction;
        }

        /// <summary>
        /// The entire string provided to the action
        /// </summary>
        public string args;
        /// <summary>
        /// The first word provided to the action
        /// </summary>
        public string cmdName;
        /// <summary>
        /// The remaining words after the first word provided to the action
        /// </summary>
        public string cmdArgs;
        public ScriptLine curLine;
        void RunScriptLine(ScriptLine line) {
            actionIndex++;
            curLine = line;
            if (ShouldDoLine(line)) {
                lastConditionFailed = false;
            } else {
                lastConditionFailed = true;
                return;
            }

            args = ParseMessage(line.actionArgs);
            string[] bits = args.SplitSpaces(2);
            cmdName = bits[0];
            cmdArgs = bits.Length > 1 ? bits[1] : "";

            if (scriptData.debugging) {
                p.Message("&lDebug: {0}", line.actionType.name);

                if (line.actionArgs != args) { p.Message("  {0}", line.actionArgs); }
                p.Message("  {0}", args);
            }

            try {
                line.actionType.Behavior(this);
            } catch (Exception e) {
                Error("C# runtime error: {0}", e);
                throw;
            }

            if (scriptData.debugging && scriptData.debuggingDelay > 0) { Thread.Sleep(scriptData.debuggingDelay); }
        }

        public bool GetDoubleRawOrVal(string arg, out double value) {
            if (NumberParser.TryParseDouble(arg, out value)) { return true; } //If got raw value, done
            if (GetDouble(arg, out value)) { return true; } //If got package value, done

            return false;
        }
        public bool GetIntRawOrVal(string arg, out int value) {
            if (NumberParser.TryParseInt(arg, out value)) { return true; } //If got raw value, done
            if (GetInt(arg, out value)) { return true; } //If got package value, done

            return false;
        }

        public bool GetDouble(string package, out double value) {
            value = 0;
            string packageValue = GetString(package);
            if (packageValue.Length == 0) { return true; } //treat an empty or undefined value as 0

            if (NumberParser.TryParseDouble(packageValue, out value)) { return true; }

            return false;
        }
        public bool GetInt(string package, out int value) {
            value = 0;
            string packageValue = GetString(package);
            if (packageValue.Length == 0) { return true; } //treat an empty or undefined value as 0

            if (NumberParser.TryParseInt(packageValue, out value)) { return true; }

            return false;
        }

        public void SetDouble(string valName, double value) {
            SetString(valName, value.ToString());
        }

        public string GetString(string stringName) {
            if (curLine != null && curLine.uses.local_packages && stringName.CaselessStarts(Script.Uses.LOCAL_PACKAGES_PREFIX)) {
                stringName = stringName.ToUpper();
                string value;
                if (localPackages.TryGetValue(stringName, out value)) {
                    return value;
                }
                else {
                    return "";
                }
            }

            if (stringName.Length > 6 && stringName.CaselessStarts("runArg")) {
                int runArgIndex;
                if (!NumberParser.TryParseInt(stringName.Substring(6), out runArgIndex)) { goto fuckyou; }
                if (runArgIndex == 0) { return originalStartLabel; }
                runArgIndex--; //RunArgs are 1-indexed by runArgs[] is 0-indexed; convert
                if (runArgIndex < 0) {
                    Error("runArg cannot be negative (got \"{0}\")", runArgIndex+1);
                    return "";
                }
                if (runArgIndex < runArgs.Count) { return runArgs[runArgIndex]; }
            }
            fuckyou:

            if (ctx != null) {
                string got = ctx.GetValue(this, stringName);
                if (got != null) return got;
            }


            string clas = null;
            string field = null;
            ReadOnlyPackages.ReadOnlyPackage rop;
            if (ReadOnlyPackages.GetField(stringName, ref clas, ref field)) {
                rop = ReadOnlyPackages.GetReadOnlyPackage(this, clas);
                if (rop != null) {
                    string got = rop.Getter(this, field);
                    if (got != null) return got;
                }
            } else {
                rop = ReadOnlyPackages.GetReadOnlyPackage(this, stringName);
                if (rop != null) return rop.Getter(this);
            }


            try {
                return scriptData.GetString(stringName, perms, script.name); //throw handled :)
            } catch (InvalidOperationException e) {
                Error(e.Message);
                return "";
            }
        }
        public void SetString(string stringName, string value) {
            if (curLine != null && curLine.uses.local_packages && stringName.CaselessStarts(Script.Uses.LOCAL_PACKAGES_PREFIX)) {
                localPackages[stringName.ToUpper()] = value;
                return;
            }

            string clas = null;
            string field = null;
            ReadOnlyPackages.ReadOnlyPackage rop;
            if (ReadOnlyPackages.GetField(stringName, ref clas, ref field)) {
                rop = ReadOnlyPackages.GetReadOnlyPackage(this, clas);
                if (rop != null) {
                    string got = rop.Getter(this, field);
                    if (got != null) {
                        Error("You cannot set a value to the preset package \"{0}.{1}\" because it is read only", rop.GetType().Name, field); return;
                    }
                }
            } else {
                rop = ReadOnlyPackages.GetReadOnlyPackage(this, stringName);
                if (rop != null) { Error("You cannot set a value to the preset package \"{0}\" because it is read only", rop.GetType().Name); return; }
            }

            try {
                scriptData.SetString(stringName, value, perms, script.name); //throw handled :)
            } catch (InvalidOperationException e) {
                Error(e.Message);
            }
        }

        public const char beginParseSymbol = '{';
        public const char endParseSymbol = '}';
        const int maxRecursions = 32;
        string ParseMessage(string message, int recursions = 0) {
            if (recursions == 0) { message = ReplaceAts(message); } else if (recursions > maxRecursions) {
                Error("More than {0} recursions occurred while trying to unwrap package value(s) from: \"{1}\"", maxRecursions, message);
                p.Message("To prevent an infinite loop, this is not allowed.");
                return message;
            }
            int beginIndex = message.IndexOf(beginParseSymbol); int endIndex = message.IndexOf(endParseSymbol);
            if (beginIndex == -1 || endIndex == -1) { return message; }
            if (beginIndex > endIndex) {
                Error("A closing curly bracket should not appear before an opening curly bracket."); return message;
            }

            //       oBI                         
            //        4         9 10  12        1718       
            //H e y _ { n a m e } , _ { m o o d } ? 

            //Hey_{name},_{mood}?

            StringBuilder parsed = new StringBuilder(message.Length);

            int openingBracketIndex = -1;
            int indexOfEndOfLastParse = 0;
            for (int i = 0; i < message.Length; i++) {
                char curChar = message[i];
                if (curChar == beginParseSymbol) { openingBracketIndex = i; } else if (curChar == endParseSymbol) {
                    if (openingBracketIndex == -1) {
                        continue;
                    }

                    parsed.Append(message.Substring(indexOfEndOfLastParse, openingBracketIndex - indexOfEndOfLastParse)); //"Hey_" / ",_"

                    openingBracketIndex++;
                    //begin at index 5 for a length of 4 characters
                    parsed.Append(GetString(message.Substring(openingBracketIndex, i - openingBracketIndex))); //"name" / "mood"

                    indexOfEndOfLastParse = i + 1; //set the "start" to index 10
                    openingBracketIndex = -1;
                }
            }
            //last part
            parsed.Append(message.Substring(indexOfEndOfLastParse, message.Length - indexOfEndOfLastParse)); // "?"

            //return parsed.ToString();
            return ParseMessage(parsed.ToString(), recursions + 1);
        }

        string ReplaceAts(string message) {
            if (message.IndexOf('@') == -1) { return message; }
            message = message.Replace("@p", p.name);
            message = message.Replace("@truename", p.truename);
            message = message.Replace("@nick", NameUtils.MakeNatural(p.DisplayName));
            message = message.Replace("@color", p.color);
            return message;
        }

        public void ErrorAbove() {
            _Error("See above the dotted line.");
        }
        public void Error(string reason, params object[] args) {
            reason = string.Format(reason, args);
            _Error(reason);
        }
        void _Error(string reason) {
            p.Message("----------------");
            p.Message("&WA script error has occurred");
            p.Message("&WOrigin: &S{0} {1}", script.name, startLabel);
            p.Message("&WCulprit: &S{0} at line {1}", curLine.scriptName, curLine.lineNumber);
            p.Message("&WReason: &S{0}", reason);
            ScriptActions.Terminate.Do(this);
        }
    }
    // ----------------------------------------------------------------- Actions
    public static class ScriptActions {

        [Flags]
        public enum Cat : int {
            None          = 0,
            Basic         = 1 <<  0,
            Control_Flow  = 1 <<  1,
            Messages      = 1 <<  2,
            Packages      = 1 <<  3,
            Math          = 1 <<  4,
            Random        = 1 <<  5,
            Colors        = 1 <<  6,
            Player        = 1 <<  7,
            Items         = 1 <<  8,
            World         = 1 <<  9,
            Player_Events = 1 << 10,
            Plugins       = 1 << 11,
            String        = 1 << 12,
        }

        public static Dictionary<string, ScriptAction> Dic = new Dictionary<string, ScriptAction>();
        public static void PluginLoad() {
            Dic = new Dictionary<string, ScriptAction>();
            IEnumerable<Type> scriptActions = Wizardry.GetDerivedTypesFor(typeof(ScriptAction));

            foreach (Type t in scriptActions) {
                ScriptAction scriptAction;
                //Log.Msg("{0} becomes {1}", t.Name, t.Name.Substring("Action".Length).ToLowerInvariant());
                try {
                    scriptAction = (ScriptAction)Activator.CreateInstance(t);
                } catch (MemberAccessException) {
                    //Catch exception when trying to create abstract instances. Do nothing in this case
                    continue;
                }

                Dic[scriptAction.name] = scriptAction;
            }
        }
        public static ScriptAction GetAction(string actionType) {
            ScriptAction action;
            if (!Dic.TryGetValue(actionType, out action)) { return null; }
            return action;
        }

        public abstract class ScriptAction {
            public abstract Cat cat { get; }
            public abstract string[] documentation { get; }
            public abstract string name { get; }
            public abstract void Behavior(ScriptRunner run);


            protected bool GetDoubleRawOrVal(ScriptRunner run, string arg, out double value) {
                if (run.GetDoubleRawOrVal(arg, out value)) { return true; }

                NumberConversionFailure(run, arg, "number");
                return false;
            }
            protected bool GetIntRawOrVal(ScriptRunner run, string arg, out int value) {
                if (run.GetIntRawOrVal(arg, out value)) { return true; }

                NumberConversionFailure(run, arg, "integer");
                return false;
            }
            protected bool GetDouble(ScriptRunner run, string arg, out double value) {
                if (run.GetDouble(arg, out value)) { return true; }

                NumberConversionFailure(run, arg, "number");
                return false;
            }
            protected bool GetInt(ScriptRunner run, string arg, out int value) {
                if (run.GetInt(arg, out value)) { return true; }

                NumberConversionFailure(run, arg, "integer");
                return false;
            }
            void NumberConversionFailure(ScriptRunner run, string arg, string numType) {
                string stringValue = run.GetString(arg);
                run.Error("Action {0} only takes {1} values but {2} has the value of \"{3}\".",
                    name, numType, arg, Show.EscapeColorCodes(stringValue, "&S"));
            }

            protected bool GetCoordsFloat(ScriptRunner run, string arg, out Vec3F32 coords) {
                string[] stringCoords = arg.SplitSpaces();
                coords = new Vec3F32();
                if (stringCoords.Length < 3) { run.Error("Not enough arguments for {0}", name); return false; }
                if (!CommandParser2.GetCoords(run.p, stringCoords, 0, ref coords)) { run.ErrorAbove(); return false; }
                return true;
            }
            protected bool GetCoords(ScriptRunner run, out Vec3S32 coords) {
                string[] stringCoords = run.args.SplitSpaces();
                coords = new Vec3S32();
                if (stringCoords.Length < 3) { run.Error("Not enough arguments for {0}", name); return false; }
                if (!CommandParser.GetCoords(run.p, stringCoords, 0, ref coords)) { run.ErrorAbove(); return false; }
                return true;
            }
            protected static void SendMOTD(ScriptRunner run, string motd) {
                run.p.Send(Packet.Motd(run.p, motd));
                if (run.p.Supports(CpeExt.HackControl)) {
                    run.p.Send(Hacks.MakeHackControl(run.p, motd));
                }
            }
        }

        public class Message : ScriptAction {
            public override Cat cat { get { return Cat.Basic | Cat.Messages; } }
            public override string[] documentation { get { return new string[] {
                "[message]",
                "    sends a message to the player.",
                "    Use @p to substitute the player's name (includes the +)",
                "    Use @nick to subtitute for a more natural version of player's name (e.g. Mike_30+ becomes Mike)",
                "    Use @color to substitute for the player's currently set color code"
            }; } }

            public override string name { get { return "msg"; } }

            public override void Behavior(ScriptRunner run) {
                if (!(run.hasCef && run.curLine.uses.cef) && ScriptRunner.isCefMessage(run.args)) { return; }
                run.amountOfCharsInLastMessage = run.args.Length;
                run.p.Message(run.args);
            }
        }
        public class Chatsound : ScriptAction {
            public override Cat cat { get { return Cat.Plugins; } }

            public override string[] documentation { get { return new string[] {
                "me [chatsound]",
                "    Plays a chatsound for this player, as if coming from self.",
                "    The player must have chatsounds plugin v3.13 or newer to hear sounds from cs Actions.",
                "    https://github.com/SpiralP/classicube-chatsounds-plugin",
                "cs pos [block coords] [chatsound]",
                "    Plays a chatsound for this player, as if coming from the given coordinates.",
                "cs bot [botName] [chatsound]",
                "    Plays a chatsound for this player, as if coming from the given bot or tempbot.",
            }; } }

            public override string name { get { return "cs"; } }

            protected virtual string InMyHeadArg { get { return "me"; } }
            /// <summary>
            /// Player(s) who can actually hear the sound
            /// </summary>
            List<Player> GetTargets(ScriptRunner run) {
                return Listeners(run)
                    .Where((p) => HasPlugin._HasPlugin(p, "cs", minCsVersion))
                    .ToList();
            }
            /// <summary>
            /// Player(s) who could potentially hear the sound
            /// </summary>
            protected virtual List<Player> Listeners(ScriptRunner run) { return new List<Player> { run.p }; }

            static Version minCsVersion = new Version("3.13");
            public override void Behavior(ScriptRunner run) {
                if (run.cmdArgs == "") {
                    run.Error("Not enough arguments provided for chatsound Action");
                    return;
                }

                string func = run.cmdName.ToLower();
                if (_Behavior(run, func)) return;

                run.Error("Unknown argument {0} for chatsound Action", func);
            }
            protected virtual bool _Behavior(ScriptRunner run, string func) {
                if (func == InMyHeadArg) {
                    Me(run, run.cmdArgs);
                    return true;
                }
                if (func == "pos") {
                    Pos(run);
                    return true;
                }
                if (func == "bot") {
                    string[] bits = run.cmdArgs.SplitSpaces(2);
                    if (bits.Length != 2) {
                        run.Error("Not enough arguments provided for {0} bot Action", name);
                        return true;
                    }
                    string botName = bits[0];
                    string chatsound = bits[1];
                    Entity(run, botName, chatsound, GetBot);
                    return true;
                }
                return false;
            }
            void Me(ScriptRunner run, string chatsound) {
                chatsound = GetFormatted(run, "cs", chatsound);
                if (chatsound == null) return;
                GetTargets(run).ForEach((p) => p.Session.SendMessage(CpeMessageType.Normal, chatsound));
            }
            void Pos(ScriptRunner run) {
                string[] bits = run.cmdArgs.SplitSpaces(4);
                if (bits.Length != 4) {
                    run.Error("Not enough arguments provided for {0} pos Action", name);
                    return;
                }
                string sCoords = String.Format("{0} {1} {2}", bits[0], bits[1], bits[2]);
                string chatsound = bits[3];
                Vec3F32 pos;
                if (!GetCoordsFloat(run, sCoords, out pos)) return;

                //Rounding cuts down on characters and the precision lost doesn't matter much for sound position
                string prefix = String.Format("cspos {0} {1} {2}",
                    Math.Round(pos.X, 1),
                    Math.Round(pos.Y, 1),
                    Math.Round(pos.Z, 1)
                    );
                chatsound = GetFormatted(run, prefix, chatsound);
                if (chatsound == null) return;

                GetTargets(run).ForEach((p) => p.Session.SendMessage(CpeMessageType.Normal, chatsound));
            }
            protected void Entity(ScriptRunner run, string targetArg, string chatsound, Func<Player, string, Entity> GetEntity) {

                List<Player> players = GetTargets(run);
                foreach (Player p in players) {
                    Entity e = GetEntity(p, targetArg);
                    if (e == null) {
                        //p.Message("FAILED to play a chatsound to you: Could not find entity \"{0}\" to play from",
                        //    string.IsNullOrEmpty(targetArg) ? "null" : targetArg);
                        continue;
                    }
                    byte ID;
                    if (e == p) {
                        ID = Entities.SelfID;
                    } else {
                        if (!p.EntityList.GetID(e, out ID)) {
                            //if (e is Player ePlayer) 
                            //    p.Message("FAILED to play a chatsound to you: Could not find entity ID for {0}", p.FormatNick(ePlayer.name));
                            //if (e is PlayerBot eBot) {
                            //    p.Message("FAILED to play a chatsound to you: Could not find entity ID for bot {0}", eBot.DisplayName);
                            //}
                            continue;
                        }
                    }
                    string prefix = "csent " + ID;
                    string formattedChatsound = GetFormatted(run, prefix, chatsound);
                    if (formattedChatsound == null) continue;

                    p.Session.SendMessage(CpeMessageType.Normal, formattedChatsound);
                }
            }
            PlayerBot GetBot(Player p, string botName) {
                object o;
                if (p.Extras.TryGet("TempBot_BotList", out o)) {
                    //Player's current Tempbots, shared and used by CustomModels plugin
                    List<PlayerBot> tBots = (List<PlayerBot>)o;

                    for (int i = 0; i < tBots.Count; i++) {
                        if (i >= tBots.Count) { break; } //The list may change length while we're iterating
                        try {
                            PlayerBot b = tBots[i];
                            if (!b.name.CaselessEq(botName)) continue;
                            return b;
                        } catch {
                            //In case a thread-related error occurs
                            break;
                        }
                    }
                }

                PlayerBot[] levelBots = p.level.Bots.Items;
                foreach (PlayerBot b in levelBots) {
                    if (!b.name.CaselessEq(botName)) continue;
                    return b;
                }
                return null;
            }

            string GetFormatted(ScriptRunner run, string prefix, string chatsound) {
                chatsound = prefix + " " + chatsound;

                if (chatsound.Length > NetUtils.StringSize) {
                    run.Error("Chatsound \"{0}\" is {1} characters but must be {2} at most.", chatsound, chatsound.Length, NetUtils.StringSize);
                    return null;
                }

                return chatsound;
            }
        }
        public class LocalChatsound : Chatsound {
            public override string[] documentation { get { return new string[] {
                "all [chatsound]",
                "    Plays a chatsound for everyone in the level, as if coming from themselves",
                "    The player(s) must have chatsounds plugin v3.13 or newer to hear sounds from cs Actions.",
                "    https://github.com/SpiralP/classicube-chatsounds-plugin",
                "localcs pos [block coords] [chatsound]",
                "    Plays a chatsound for everyone in the level, as if coming from the given coordinates.",
                "localcs bot [botName] [chatsound]",
                "    Plays a chatsound for everyone in the level, as if coming from the given bot or tempbot.",
                "localcs me [chatsound]",
                "    Plays a chatsound for everyone in the level, as if coming from the player who triggered the script.",
            }; } }

            public override string name { get { return "localcs"; } }

            protected override string InMyHeadArg { get { return "all"; } }
            /// <summary>
            /// Player(s) who could potentially hear the sound
            /// </summary>
            protected override List<Player> Listeners(ScriptRunner run) {
                Player[] players = PlayerInfo.Online.Items;
                List<Player> listeners = new List<Player>();

                foreach (Player pl in players) {
                    if (!Chat.FilterLevel(pl, run.startingLevel)) continue;
                    if (Chat.Ignoring(pl, run.p)) continue;
                    if (!run.p.CanSee(pl)) continue;
                    listeners.Add(pl);
                }
                return listeners;
            }
            protected override bool _Behavior(ScriptRunner run, string func) {
                if (func == "me") {
                    Entity(run, null, run.cmdArgs, (p, _) => run.p);
                    return true;
                }
                return base._Behavior(run, func);
            }
        }
        public class CpeMessage : ScriptAction {
            public override Cat cat { get { return Cat.Messages; } }
            public override string[] documentation { get { return new string[] {
                "[cpe message field] <message>",
                "    same as msg, but allows you to send to the other special chat fields in top right, bottom right, or center.",
                "    valid cpe message fields are: "+ScriptRunner.CPE_FIELD_NAMES,
                "    However, unlike msg, these are limited to 64 characters at most. Remember, color codes count as 2 characters!",
                "    The \"announce\" fields automatically disappear after 5 seconds.\",",
                "    The rest stay forever unless you reset them by sending a completely blank message (or the player leaves the map).",
                "    Blank example: \"cpemsg bot3\"",
            }; } }

            public override string name { get { return "cpemsg"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdName == "") { run.Error("Not enough arguments for cpemsg"); return; }
                CpeMessageType type = ScriptRunner.GetCpeMessageType(run.cmdName);
                if (type == CpeMessageType.Announcement || type == CpeMessageType.BigAnnouncement || type == CpeMessageType.SmallAnnouncement) {
                    run.amountOfCharsInLastMessage = run.cmdArgs.Length;
                }
                run.p.SendCpeMessage(type, run.cmdArgs, ScriptRunner.CpeMessagePriority);
            }
        }
        public class LocalMessage : ScriptAction {
            const string CPE_CHAT_NAME = "chat";
            public override Cat cat { get { return Cat.Messages; } }
            public override string[] documentation { get { return new string[] {
                "[cpe message field] <message>",
                "    same as cpemsg, but sends to all players in the level similar to death messages and local chat.",
                "    To send a message to normal chat, use \""+CPE_CHAT_NAME+"\" for [cpe message field]"
            }; } }

            public override string name { get { return "localmsg"; } }

            public override void Behavior(ScriptRunner run) {

                CpeMessageType type = ScriptRunner.GetCpeMessageType(run.cmdName);

                //We want the user to be explicit about sending to chat, rather than it happening accidentally
                //e.g. avoid "localmsg Hello everyone!" -> "everyone!"
                if (type == CpeMessageType.Normal && run.cmdName != CPE_CHAT_NAME) {
                    run.Error("Invalid cpe message field \"{0}\" in localmessage", run.cmdName);
                    return;
                }

                //Gutted version of
                //Chat.MessageFrom(ChatScope scope, Player source, string msg, object arg, ChatMessageFilter filter, bool relay = false)
                //We needed to get rid of the event call
                //Plus use CpeMessage

                Player[] players = PlayerInfo.Online.Items;
                foreach (Player pl in players) {
                    if (!Chat.FilterLevel(pl, run.startingLevel)) continue;
                    if (Chat.Ignoring(pl, run.p)) continue;

                    if (type == CpeMessageType.Normal) { pl.Message(run.cmdArgs); }
                    else { pl.SendCpeMessage(type, run.cmdArgs, ScriptRunner.CpeMessagePriority); }
                }
            }
        }
        public class MenuMessage : ScriptAction {
            public override Cat cat { get { return Cat.Messages; } }
            public override string[] documentation { get { return new string[] {
                "[cpe message field] <message>",
                "    same as cpemsg for announcements, but stays on the screen instead of disappearing after 5 seconds.",
                "    valid cpe message fields are: announce, bigannounce, smallannounce",
            }; } }

            public override string name { get { return "menumsg"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdName == "") { run.Error("Not enough arguments for menumsg"); return; }
                CpeMessageType type = ScriptRunner.GetCpeMessageType(run.cmdName);
                if (type == CpeMessageType.Announcement || type == CpeMessageType.BigAnnouncement || type == CpeMessageType.SmallAnnouncement) {
                    run.scriptData.persistentAnnouncements.SendAnnouncement(type, run.cmdArgs);
                    return;
                }
                run.Error("Invalid cpe message type for {0}", name);
            }
        }
        public class Delay : ScriptAction {
            public override Cat cat { get { return Cat.Basic; } }
            public override string[] documentation { get { return new string[] {
                "[number or package]",
                "    Makes the script pause for the amount of milliseconds specified.",
            }; } }

            public override string name { get { return "delay"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.noDelay) {
                    run.Error("Delay is not allowed in the context this script has been ran from.");
                    return;
                }
                int delay;
                if (!GetIntRawOrVal(run, run.cmdName, out delay)) { return; }
                //Thread.Sleep(delay);
                
                // Instead of just sleeping the thread, we keep track of it with a monitor so that we can reactivate it when needed
                // We can do this because the thread is not doing anything, so monitoring it gives us more control
                lock (run.delayThread) {
                    if (run.cancelled) { return; }
                    Monitor.Wait(run.delayThread, TimeSpan.FromMilliseconds(delay));
                }
            }
        }
        public class Jump : ScriptAction {
            public override Cat cat { get { return Cat.Basic | Cat.Control_Flow; } }
            public override string[] documentation { get { return new string[] {
                "[#label]",
                "    Makes the script go to the specified label and keep running from there.",
            }; } }

            public override string name { get { return "jump"; } }

            public override void Behavior(ScriptRunner run) {
                string jumpLabel;
                List<string> newRunArgs;
                ScriptRunner.UnsplitLabelAndRunArgs(run.args, out jumpLabel, out newRunArgs, run.curLine.uses.convertRunArgUnderscores);
                if (newRunArgs != null) {
                    run.runArgs = new List<string>(newRunArgs);
                    //Replace cur scriptrunner's runArgs with the ones specified from the jump args
                }

                if (!run.script.GetLabel(jumpLabel, out run.actionIndex)) {
                    run.Error("Unknown label \"" + jumpLabel + "\".");
                    run.p.Message(CmdScript.labelHelp);
                }
            }
        }
        public class Goto : Jump {
            public override Cat cat { get { return Cat.Control_Flow; } }
            public override string[] documentation { get { return new string[] {
                "[#label]",
                "    This is the same as jump, but with a big exception:",
                "    If you use \"goto\" in a label that you called with the \"call\" Action, then the script will not come back to run what was after the call.",
                "    In other words, this performs a jump and clears the call stack",
            }; } }

            public override string name { get { return "goto"; } }

            public override void Behavior(ScriptRunner run) {
                run.comebackToIndex.Clear();
                base.Behavior(run);
            }
        }
        public class Call : Jump {
            public override Cat cat { get { return Cat.Basic | Cat.Control_Flow; } }
            public override string[] documentation { get { return new string[] {
                "[#label]",
                "    Like jump, but once it reaches a \"quit\" in the [#label] called, instead of quitting, it will come back and run what comes after the call.",
                "    This is useful because it lets you repeat a set of actions many times without copy pasting the actions all over the place.",
            }; } }

            public override string name { get { return "call"; } }

            public override void Behavior(ScriptRunner run) {
                run.comebackToIndex.Add(run.actionIndex);
                base.Behavior(run);
            }
        }
        public class NewThread : ScriptAction {
            public override Cat cat { get { return Cat.Control_Flow; } }
            public override string[] documentation { get { return new string[] {
                "[#label]",
                "    Like call, but allows the script to continue running without taking into account any of the delays in the label you called.",
                "    This action may take a little bit of time to start up. If you want to make sure it always occurs BEFORE the actions you put next,",
                "    you should add a little bit of delay (around 500 perhaps) after doing a newthread action.",
            }; } }

            public override string name { get { return "newthread"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdName.Length == 0) { run.Error("Please specify a label and or runArgs for the newthread to run with."); return; }
                if (run.newthreads.Count > run.perms.newThreadLimit) {
                    run.Error("You may only run {0} threads at the same time.", run.perms.newThreadLimit);
                    return;
                }

                string newThreadLabel;
                List<string> newThreadRunArgs;
                ScriptRunner.UnsplitLabelAndRunArgs(run.args, out newThreadLabel, out newThreadRunArgs, run.curLine.uses.convertRunArgUnderscores);

                if (newThreadRunArgs == null) {
                    //no new runArgs were specified
                    newThreadRunArgs = new List<string>(run.runArgs); //clone it so changing args in newthread doesn't change them in this script, yikes
                }

                if (!run.script.HasLabel(newThreadLabel)) { run.Error("Unknown newthread label \"" + newThreadLabel + "\"."); return; }

                ScriptRunner scriptRunner = new ScriptRunner(run.p, run.startingLevel, run.script.name, newThreadLabel, run.perms, run.repeatable, run.cmdData, newThreadRunArgs, run.ctx);
                scriptRunner.thisBool = run.thisBool; //make sure they identical so when Terminate happens in the new thread, it allows this script to run again (yes its stupid, yes scripts like elysium rely on this behavior)
                if (scriptRunner.script == null) { run.Error("Could not compile script or could not create script runner instance for newthread"); return; }
                run.DoNewThreadRunScript(scriptRunner);
            }
        }
        public class Quit : ScriptAction {
            public override Cat cat { get { return Cat.Basic | Cat.Control_Flow; } }
            public override string[] documentation { get { return new string[] {
                "",
                "    Typically this tells the script to stop running.",
                "    If we are in a label ran with the \"call\" Action, this causes the script to return to where it was called from.",
                "    Be careful not to forget this. Without a \"quit\", the script will keep running and do actions from other labels below.",
            }; } }

            public override string name { get { return "quit"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.comebackToIndex.Count == 0) { Terminate.Do(run); return; }

                //make the index where it left off
                run.actionIndex = run.comebackToIndex[run.comebackToIndex.Count - 1];
                run.comebackToIndex.RemoveAt(run.comebackToIndex.Count - 1);

                if (run.curLine.uses.quitResetsRunArgs) { run.runArgs = new List<string>(); }
            }
        }
        public class Terminate : ScriptAction {
            public override Cat cat { get { return Cat.Control_Flow; } }
            public override string[] documentation { get { return new string[] {
                "",
                "    This tells the script to stop running completely, even if we are in a nested label that was called from somewhere else using \"call\"",
            }; } }

            public override string name { get { return "terminate"; } }

            public override void Behavior(ScriptRunner run) {
                Do(run);
            }
            public static void Do(ScriptRunner run) {
                //make the index at the end so it's completely finished
                run.actionIndex = run.script.actions.Count;
                foreach (Thread thread in run.newthreads) {
                    thread.Join();
                }
                //p.Message("Putting thisBool to false and quitting the entire script.");
                if (!run.repeatable) run.p.Extras[run.thisBool] = false;
                if (run.allowMBrepeat) { run.p.prevMsg = ""; } //Allow repeat if AllowMBRepeat action was called
            }
        }
        public class Cmd : ScriptAction {
            public override Cat cat { get { return Cat.Basic; } }
            public override string[] documentation { get { return new string[] {
                "[command] <command arguments>",
                "    Runs the given command with the given arguments.",
                "    You can use @p and @nick to substitute player names just like in msg.",
            }; } }

            public override string name { get { return "cmd"; } }

            public override void Behavior(ScriptRunner run) {
                Command cmd = null;
                if (!run.ValidateCommand(out cmd)) {
                    return;
                }
                run.DoCmd(cmd, run.cmdArgs);
            }
        }
        public class Set : ScriptAction {
            public override Cat cat { get { return Cat.Basic | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [value]",
                "    Sets the [value] of [package]. If you want to set the value of a package to the value of another package, you have to unwrap it in the value argument with { }.",
                "    For example:",
                "-       set maxHealth 10",
                "-       set myHealth {maxHealth}",
                "    This results in myHealth with a value of \"10\".",
                "    If you fail to unwrap maxHealth you would be left with a text value of \"maxHealth\" for myHealth, which is definitely not what you want in this case.",
            }; } }

            public override string name { get { return "set"; } }

            public override void Behavior(ScriptRunner run) {
                run.SetString(run.cmdName, run.cmdArgs);
            }
        }
        public class ResetActionCount : ScriptAction {
            public override Cat cat { get { return Cat.Control_Flow; } }
            public override string[] documentation { get { return new string[] {
                "",
                "    Resets the total number of actions this script performs, allowing it to continue for a longer period of time before automatically shutting off.",
                "    This Action should be used sparingly in order to enable persistent (infinitely running) game loops.",
            }; } }
            public override string name { get { return "resetactioncount"; } }
            public override void Behavior(ScriptRunner run) { run.ResetActionCounter(); }
        }

        public abstract class SetMath : ScriptAction {
            public override string[] documentation { get { throw new MemberAccessException(); } }

            public override string name { get { throw new MemberAccessException(); } }

            public override void Behavior(ScriptRunner run) {
                double a, b, result;
                if (!ValidateNumberOperation(run, out a, out b)) { return; }

                try {
                    result = Op(a, b);
                } catch (DivideByZeroException) {
                    run.Error("Cannot divide {0}={1} by {2}={3} because division by zero does not result in a real number.", run.cmdName, a, run.cmdArgs, b);
                    return;
                }
                run.SetDouble(run.cmdName, result);
            }
            bool ValidateNumberOperation(ScriptRunner run, out double doubleValue, out double doubleValue2) {
                doubleValue2 = 0;
                if (!GetDouble(run, run.cmdName, out doubleValue)) {
                    return false;
                }
                if (!GetDoubleRawOrVal(run, run.cmdArgs, out doubleValue2)) { return false; }

                return true;
            }
            protected abstract double Op(double a, double b);
        }
        public class SetAdd : SetMath {
            public override Cat cat { get { return Cat.Basic | Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Adds the second argument to the first argument.",
                "    For example:",
                "-       set healthPotionBoost 5",
                "-       set maxHealth 10",
                "-       set myHealth {maxHealth}",
                "-       setadd myHealth healthPotionBoost",
                "    This results in myHealth with a value of \"15\".",
                "    Or use a literal number:",
                "-       setadd myHealth 3",
                "    This results in myHealth with a value of \"13\" (assuming it was 10 to begin with).",
            }; } }

            public override string name { get { return "setadd"; } }

            protected override double Op(double a, double b) {
                return a + b;
            }
        }
        public class SetSub : SetMath {
            public override Cat cat { get { return Cat.Basic | Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Same as setadd, but subtracts.",
            }; } }

            public override string name { get { return "setsub"; } }

            protected override double Op(double a, double b) {
                return a - b;
            }
        }
        public class SetMul : SetMath {
            public override Cat cat { get { return Cat.Basic | Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Same as setadd, but multiplies.",
            }; } }

            public override string name { get { return "setmul"; } }

            protected override double Op(double a, double b) {
                return a * b;
            }
        }
        public class SetDiv : SetMath {
            public override Cat cat { get { return Cat.Basic | Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Same as setadd, but divides.",
            }; } }

            public override string name { get { return "setdiv"; } }

            protected override double Op(double a, double b) {
                if (b == 0) throw new DivideByZeroException();
                return a / b;
            }
        }
        public class SetMod : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Sets the first argument to the remainder of an integer division between the first argument and the second argument.",
                "    This is the equivalent of \"firstArg = firstArg % secondArg;\" in c-like languages.",
            }; } }

            public override string name { get { return "setmod"; } }

            protected override double Op(double a, double b) {
                if (b == 0) throw new DivideByZeroException();

                //https://stackoverflow.com/questions/1082917/mod-of-negative-number-is-melting-my-brain
                double r = a % b;
                return r < 0 ? r + b : r;
            }
        }
        public class SetPow : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Performs a math \"power of\" operation on [package] and sets that as its new value.",
                "    For instance, with 3 as the second arg, you can calculate the 3D volume of a number.",
            }; } }

            public override string name { get { return "setpow"; } }

            protected override double Op(double a, double b) {
                return Math.Pow(a, b);
            }
        }
        public class SetSin : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Calculates sine of [number or package] and inserts it into [package]",
            }; } }

            public override string name { get { return "setsin"; } }

            protected override double Op(double a, double b) {
                return Math.Sin(b);
            }
        }
        public class SetCos : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Calculates cosine of [number or package] and inserts it into [package]",
            }; } }

            public override string name { get { return "setcos"; } }

            protected override double Op(double a, double b) {
                return Math.Cos(b);
            }
        }
        public class SetTan : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Calculates the tangent of [number or package] and inserts it into [package].",
                "    The specified angle will be treated as radians.",
            }; } }

            public override string name { get { return "settan"; } }

            protected override double Op(double a, double b) {
                return Math.Tan(b);
            }
        }
        public class SetArcSin : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Calculates the angle whose sine is equal to [number or package].",
                "    The calculated angle will be in radians.",
            }; } }

            public override string name { get { return "setarcsin"; } }

            protected override double Op(double a, double b) {
                return Math.Asin(b);
            }
        }
        public class SetArcCos : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Calculates the angle whose cosine is equal to [number or package].",
                "    The calculated angle will be in radians.",
            }; } }

            public override string name { get { return "setarccos"; } }

            protected override double Op(double a, double b) {
                return Math.Acos(b);
            }
        }
        public class SetArcTan : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Calculates the angle whose tangent is equal to [number or package].",
                "    The calculated angle will be in radians.",
            }; } }

            public override string name { get { return "setarctan"; } }

            protected override double Op(double a, double b) {
                return Math.Atan(b);
            }
        }
        public class SetRadToDeg : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Converts [number or package] from radians into degrees.",
            }; } }

            public override string name { get { return "setradtodeg"; } }

            protected override double Op(double a, double b)
            {
                double degrees = (180 / Math.PI) * b;
                return degrees;
            }
        }
        public class SetDegToRad : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Converts [number or package] from degrees into radians.",
            }; } }

            public override string name { get { return "setdegtorad"; } }

            protected override double Op(double a, double b)
            {
                double radians = (Math.PI / 180) * b;
                return radians;
            }
        }
        public class SetSqrt : SetMath {
            public override Cat cat { get { return Cat.Math; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package]",
                "    Calculates the square root of [number or package] and inserts it into [package].",
            }; } }

            public override string name { get { return "setsqrt"; } }

            protected override double Op(double a, double b) {
                return Math.Sqrt(b);
            }
        }

        public class SetRandRange : ScriptAction {
            public override Cat cat { get { return Cat.Random | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package] [number or package]",
                "    Sets the first argument to a random integer that is within the range of the second and third args.",
                "    For example:",
                "-       setrandrange attackDamage 1 5",
                "    attackDamage can have the value of 1, 2, 3, 4, or 5, randomly chosen.",
            }; } }

            public override string name { get { return "setrandrange"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.SplitSpaces();
                if (bits.Length < 3) { run.Error("Not enough arguments for SetRandRange action"); return; }
                int min, max;
                if (!GetIntRawOrVal(run, bits[1], out min)) { return; }
                if (!GetIntRawOrVal(run, bits[2], out max)) { return; }
                if (min > max) { run.Error("Min value for SetRandRange must be smaller than max value."); return; }
                run.SetDouble(bits[0], ScriptRunner.RandomRange(min, max));
            }
        }
        public class SetRandRangeDecimal : ScriptAction {
            public override Cat cat { get { return Cat.Random | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [number or package] [number or package]",
                "    Sets the first argument to a random number that is within the range of the second and third args.",
                "    This is identical to setrandrange, except this time the range can truly result in any number, and will most often be something fractional with a decimal place.",
                "    For example:",
                "-       setrandrangedecimal attackDamage 1 5",
                "    attackDamage could have a value of 0.306, 2.4553, 4.853, etc.",
            }; } }

            public override string name { get { return "setrandrangedecimal"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.SplitSpaces();
                if (bits.Length < 3) { run.Error("Not enough arguments for SetRandRangeDecimal action"); return; }
                double min, max;
                if (!GetDoubleRawOrVal(run, bits[1], out min)) { return; }
                if (!GetDoubleRawOrVal(run, bits[2], out max)) { return; }
                if (min > max) { run.Error("Min value for SetRandRangeDecimal must be smaller than max value."); return; }
                run.SetDouble(bits[0], ScriptRunner.RandomRangeDouble(min, max));
            }
        }
        public class SetRandList : ScriptAction {
            public override Cat cat { get { return Cat.Random | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [value1]|[value2]|[value3] etc...",
                "    Sets the first argument to one of the given values that are separated by the | symbol.",
                "    For example:",
                "-       setrandlist myWarriorName Zog the Destroyer|Kron the Cunning|Dunidas of Kas",
                "    myWarriorName could be \"Zog the Destroyer\", \"Kron the Cunning\", or \"Dunidas of Kas\", chosen randomly.",
                "    Note that if you want to use a package as one or more of the values you must unwrap it, just like the set action.",
            }; } }

            public override string name { get { return "setrandlist"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdArgs == "") { run.Error("SetRandList requires a list of values to choose from separated by the | character."); return; }
                run.SetString(run.cmdName, ScriptRunner.RandomEntry(run.cmdArgs.Split(ScriptRunner.pipeChar)));
            }
        }

        public abstract class SetRoundCore : ScriptAction {
            public override string[] documentation { get { throw new MemberAccessException(); } }

            public override string name { get { throw new MemberAccessException(); } }

            public override void Behavior(ScriptRunner run) {
                double value;
                if (run.cmdName.Length == 0) { run.Error("No value provided to round."); return; }
                if (!GetDouble(run, run.cmdName, out value)) { return; }
                run.SetDouble(run.cmdName, (int)Op(value));
            }

            protected abstract double Op(double value);
        }
        public class SetRound : SetRoundCore {
            public override Cat cat { get { return Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package]",
                "    Rounds the value of the package to the nearest integer.",
                "    For example, 1.2 rounds to 1 and 1.6 rounds to 2. If the number ends with .5, it will round up.",
            }; } }

            public override string name { get { return "setround"; } }

            protected override double Op(double value) {
                return Math.Round(value, MidpointRounding.AwayFromZero);
            }
        }
        public class SetRoundUp : SetRoundCore {
            public override Cat cat { get { return Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package]",
                "    Rounds the value of the package up to the next integer. For example, 1.1 becomes 2.",
            }; } }

            public override string name { get { return "setroundup"; } }

            protected override double Op(double value) {
                return Math.Ceiling(value);
            }
        }
        public class SetRoundDown : SetRoundCore {
            public override Cat cat { get { return Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package]",
                "    Rounds the value of the package down to the next integer. For example, 1.9 becomes 1.",
            }; } }

            public override string name { get { return "setrounddown"; } }

            protected override double Op(double value) {
                return Math.Floor(value);
            }
        }

        public class SetFromHexColor : ScriptAction {
            public override Cat cat { get { return Cat.Colors | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [hexColor]",
                "    Converts [hexColor] into integer red, green, and blue components such that:",
                "-       setfromhexcolor myColor FF00FF",
                "    gives you the color structure:",
                "        myColor[0] = 255",
                "        myColor[1] = 0",
                "        myColor[2] = 255",
                "        myColor.Length = 3",
                "    Indices 0 1 2 correspond to Red Green and Blue respectively.",
            }; } }

            public override string name { get { return "setfromhexcolor"; } }

            public override void Behavior(ScriptRunner run) {
                string package = run.cmdName;
                string hexCode = run.cmdArgs;

                ColorDesc c;
                if (!Colors.TryParseHex(hexCode, out c)) { run.Error("setfromhexcolor: \"{0}\" is not a valid hex color.", hexCode); return; }

                run.SetDouble(package + "[0]", c.R);
                run.SetDouble(package + "[1]", c.G);
                run.SetDouble(package + "[2]", c.B);
                run.SetDouble(package + ".Length", 3);
            }

            //Unused but didn't want to throw away the code
            void AverageColors(ScriptRunner run) {
                string package = run.cmdName;
                string[] colors = run.cmdArgs.SplitSpaces();

                List<Vec3F32> vecColors = new List<Vec3F32>(colors.Length);
                Vec3F32 average = new Vec3F32();
                foreach (string color in colors) {
                    ColorDesc c;
                    if (!Colors.TryParseHex(color, out c)) { run.Error("SetAverageColor: \"{0}\" is not a valid hex color.", color); return; }
                    average += new Vec3F32(c.R / (float)Byte.MaxValue, c.G / (float)Byte.MaxValue, c.B / (float)Byte.MaxValue);
                }
                //No / operator?
                average = new Vec3F32(average.X / colors.Length, average.Y / colors.Length, average.Z / colors.Length);
                //Utils.Hex

                run.SetString(package, Utils.Hex((byte)(average.X * 255), (byte)(average.Y * 255), (byte)(average.Z * 255)));

            }
        }
        public class SetToHexColor : ScriptAction {
            public override Cat cat { get { return Cat.Colors | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [colorStructure]",
                "    Calculates the hex code based on the given [colorStructure] and inserts it into [package].",
                "    [colorStructure] represents a group of packages that are unified with a given prefix.",
                "    For example, if you run",
                "-       settohexcolor hexCode myColor",
                "    Then it is expected that you have 3 different packages like:",
                "        myColor[0] = 255",
                "        myColor[1] = 0",
                "        myColor[2] = 250.3",
                "    Indices 0 1 2 correspond to Red Green and Blue respectively.",
                "    hexCode will be set to FF00FA"
            }; } }
            public override string name { get { return "settohexcolor"; } }

            // .net Framework 4.0 Math class not have Clamp method
            double Clamp(double value, double min, double max) {
                if (value < min) return min;
                if (value > max) return max;
                return value;
            }

            public override void Behavior(ScriptRunner run) {
                string package = run.cmdName;
                string structure = run.cmdArgs;
                double r, g, b;
                run.GetDouble(structure + "[0]", out r);
                run.GetDouble(structure + "[1]", out g);
                run.GetDouble(structure + "[2]", out b);
                r = Clamp(r, 0, byte.MaxValue);
                g = Clamp(g, 0, byte.MaxValue);
                b = Clamp(b, 0, byte.MaxValue);
                run.SetString(package, Utils.Hex((byte)r, (byte)g, (byte)b).TrimStart('#'));
            }
        }

        public class Show : ScriptAction {
            public override Cat cat { get { return Cat.Basic | Cat.Messages | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] <another package> <another package> etc...",
                "    Displays the value of all the packages given, for testing and debug purposes.",
                "    All but the first argument is optional.",
                "show every single package",
                "    Displays every single non-saved package",
            }; } }

            public override string name { get { return "show"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args.CaselessEq("every single package")) {
                    run.scriptData.ShowAllStrings();
                    return;
                }
                string[] packages = run.args.SplitSpaces();

                bool saved;
                foreach (string package in packages) {
                    string value = run.GetString(package);
                    try {
                        string validatedPackage = ScriptData.ValidateStringName(package, run.perms, run.script.name, out saved); //throw handled :)
                        DisplayValue(run.p, validatedPackage, value);
                    } catch (InvalidOperationException e) {
                        //run.Error(e.Message); //Don't want this as run.GetString already provides feedback
                        return;
                    }
                }
            }
            /// <summary>
            /// Displays the value. Escapes color codes so that they can be seen plainly by replacing & with %.
            /// Does not validate the package name.
            /// </summary>
            public static void DisplayValue(Player p, string packageName, string value) {
                string color = packageName.CaselessStarts(Script.Uses.LOCAL_PACKAGES_PREFIX) ? "&3" : "&b";
                value = EscapeColorCodes(value, "&o");
                p.Message(color+"{0} &S= \"&o{1}&S\".", packageName.ToLower(), value);
            }
            public static string EscapeColorCodes(string shown, string interrupt) {
                shown = Colors.Escape(shown);
                StringBuilder sb = new StringBuilder();
                foreach (char c in shown) {
                    if (c == '&') {
                        sb.Append("%");
                        //interrupt code
                        sb.Append(interrupt);
                    } else {
                        sb.Append(c);
                    }
                }
                return sb.ToString();
            }
        }

        public class Kill : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "<message>",
                "    Kills the player with an optional public death message.",
                "    The <message> is shown to everyone who is playing on the map.",
                "    Because of this, it's highly recommended to not use the <message> argument, and instead use msg to tell the player directly why they died.",
            }; } }

            public override string name { get { return "kill"; } }

            public override void Behavior(ScriptRunner run) {
                run.p.HandleDeath(Block.Cobblestone, run.args, false, true);
            }
        }

        public class ResetData : ScriptAction {
            public override Cat cat { get { return Cat.Items | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[type] <pattern>",
                "    Used to reset data.",
                "    [type] can be",
                "        \"packages\" - resets packages",
                "        \"items\" - resets items",
                "        \"saved\" - resets saved packages related to the current script (staff only)",
                "        \"locals\" - resets local packages (see "+new Docs.TopLevelStatementsSection().Name+" section on using "+Script.Uses.LOCAL_PACKAGES+")",
                "    <pattern> is an optional search pattern that only resets matching names. If not specified, everything is reset.",
                "        Use the special characters * and ? to specify the search pattern.",
                "        * is a substitute for 0 or more characters, and ? is a substitute for 1 character.",
                "        For example:",
                "-           resetdata packages oldman_*",
                "            This resets all packages that have a name that starts with the word \"oldman_\"",
                "-           resetdata packages *_oldman",
                "            This resets all packages that have a name that ends with the word \"_oldman\"",
                "        If you do not use either * or ?, it will reset all packages which contain the pattern you specify.",
                "        For example:",
                "-           resetdata packages old",
                "            This resets all packages which have \"old\" anywhere in the name.",
                "            Note: this is actually identical to",
                "-           resetdata packages *old*",
            }; } }

            public override string name { get { return "resetdata"; } }

            public override void Behavior(ScriptRunner run) {

                //No .Contains for char in .net framework 4.0 :))
                if (run.cmdArgs.IndexOf(' ') != -1) {
                    run.Error("resetdata does not accept spaces in the <pattern> argument because packages and item names cannot have spaces.");
                    return;
                }

                if (run.cmdName.CaselessEq("locals")) {
                    if (!run.curLine.uses.local_packages) {
                        run.Error("This script does not use local packages. Therefore, resetting them will be treated as a mistake");
                        return;
                    }
                    run.ClearLocalPackages(run.cmdArgs);
                    return;
                }
                if (run.cmdName.CaselessStarts("packages")) {
                    run.scriptData.Reset(true, false, run.cmdArgs);
                    return;
                }
                if (run.cmdName.CaselessStarts("items")) {
                    if (run.perms.usesSlashStuff) { run.Error("Cannot reset items as this script uses /stuff"); return; }
                    run.scriptData.Reset(false, true, run.cmdArgs);
                    return;
                }
                if (run.cmdName.CaselessStarts("saved")) {
                    if (!run.perms.canSaveAny) { run.Error("This script has no permission to edit saved packages"); return; }
                    try {
                        run.scriptData.ResetSavedStrings(run.script.name, run.cmdArgs);
                    } catch (ArgumentException e) {
                        run.Error(e.Message);
                    }

                    return;
                }
                run.Error("You must specify what type of data to reset");
            }
        }

        public class Item : ScriptAction {
            public override Cat cat { get { return Cat.Items; } }
            public override string[] documentation { get { return new string[] {
                "[get/take] [ITEM_NAME]",
                "    Gives an item to the player or takes an item from the player.",
                "    You must use underscores instead of spaces for the item name, especially when checking if the player has an item (see \"Conditions\" further down).",
                "    This is silent if you \"get\" an item when the player already has said item, and silent if you \"take\" an item when the player doesn't have said item.",
            }; } }

            public override string name { get { return "item"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdArgs == "") { run.Error("Not enough arguments for Item action"); return; }
                if (run.cmdName == "get" || run.cmdName == "give") { run.scriptData.GiveItem(run.cmdArgs, run.perms); return; }
                if (run.cmdName == "take" || run.cmdName == "remove") { run.scriptData.TakeItem(run.cmdArgs, run.perms); return; }
                run.Error("Unknown function for Item action: \"{0}\"", run.cmdName);
            }
        }

        public class Freeze : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "",
                "    Freezes the player in place. They can still fall if mid-air or swim up and down in liquid or ladders, though.",
            }; } }

            public override string name { get { return "freeze"; } }

            public override void Behavior(ScriptRunner run) {
                run.scriptData.frozen = true;
                run.p.Send(Packet.Motd(run.p, "-hax horspeed=0.000001 jumps=0 -push"));
            }
        }
        public class Unfreeze : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "",
                "    Unfreezes the player.",
            }; } }

            public override string name { get { return "unfreeze"; } }

            public override void Behavior(ScriptRunner run) {
                run.scriptData.frozen = false;
                if (run.scriptData.customMOTD != null) {
                    SendMOTD(run, run.scriptData.customMOTD);
                } else {
                    // do not use p.SendMapMotd() because it triggers the event which makes locked model update, which we don't want
                    run.p.Send(Packet.Motd(run.p, run.p.GetMotd()));
                }
            }
        }

        public class Look : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[block coordinates]",
                "    Makes the player look at the given coordinates. They can move their camera afterwards.",
            }; } }

            public override string name { get { return "look"; } }

            public override void Behavior(ScriptRunner run) {
                Vec3S32 coords;
                if (!GetCoords(run, out coords)) { return; }
                ScriptRunner.LookAtCoords(run.p, coords);
            }
        }
        public class Stare : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "<block coordinates>",
                "    Forces the player to continually stare at the given coordinates. You can free their camera by not providing any coordinates to this action.",
            }; } }

            public override string name { get { return "stare"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.scriptData.stareCoords = null; return; }

                Vec3S32 coords;
                if (!GetCoords(run, out coords)) { return; }
                run.scriptData.stareCoords = coords;
            }
        }

        public class Env : ScriptAction {
            public override Cat cat { get { return Cat.World; } }
            public override string[] documentation { get { return new string[] {
                "[property] [value]",
                "    Temporarily changes env values for the player who runs the script.",
                "    Valid properties are currently:",
                "        sky [hex color]",
                "        cloud [hex color]",
                "        cloudspeed [speed]",
                "        cloudheight [height]",
                "        fog [hex color]",
                "        shadow [hex color]",
                "        sun [hex color]",
                "        skybox [hex color]",
                "        lavalight [hex color]",
                "        lamplight [hex color]",
                "        weather [sun/rain/snow]",
                "        maxfog [distance in blocks]",
                "        expfog [on/off]",
                "env reset",
                "    Resets all values back to default for the level or zone the player is in.",
            }; } }

            public override string name { get { return "env"; } }
            public override void Behavior(ScriptRunner run) {
                run.scriptData.env.ChangeEnv(run);
            }
        }
        public class MOTD : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[motd arguments]",
                "    Sends an MOTD to the player to control hacks using hacks flags.",
                "    To see a list of flags you can use, type /help map motd",
                "    2021/12/11: jumpheight works too now",
                "motd ignore",
                "    Resets to the default MOTD of the map.",
            }; } }

            public override string name { get { return "motd"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args.CaselessEq("ignore")) {
                    run.scriptData.customMOTD = null;
                    // do not use p.SendMapMotd() because it triggers the event which makes locked model update, which we don't want
                    run.p.Send(Packet.Motd(run.p, run.p.GetMotd()));
                    return;
                }

                run.scriptData.customMOTD = run.args;
                SendMOTD(run, run.scriptData.customMOTD);
            }
        }

        public class SetSpawn : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[block coords]",
                "    Sets the spawn of the player to the coordinates provided.",
                "    Decimal values are supported.",
            }; } }

            public override string name { get { return "setspawn"; } }

            public override void Behavior(ScriptRunner run) {
                Vec3F32 coords;
                if (!GetCoordsFloat(run, run.args, out coords)) { return; }

                Position pos = new Position();
                pos.X = (int)(coords.X * 32) + 16;
                pos.Y = (int)(coords.Y * 32) + Entities.CharacterHeight;
                pos.Z = (int)(coords.Z * 32) + 16;
                //p.Message("coords {0} {1} {2}", coords.X, coords.Y, coords.Z);
                //p.Message("pos.X {0} pos.Y {1} pos.Z {2}", pos.X, pos.Y, pos.Z);

                if (run.p.Supports(CpeExt.SetSpawnpoint)) {
                    run.p.Send(Packet.SetSpawnpoint(pos, run.p.Rot, run.p.Supports(CpeExt.ExtEntityPositions)));
                } else {
                    run.p.SendAndSetPos(pos, run.p.Rot);
                    Entities.Spawn(run.p, run.p);
                }
                run.p.Message("Your spawnpoint was updated.");
            }
        }
        public class SetDeathSpawn : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[block coords]",
                "    Changes where the player will spawn after dying.",
            }; } }

            public override string name { get { return "setdeathspawn"; } }

            public override void Behavior(ScriptRunner run) {
                Vec3S32 coords;
                if (!GetCoords(run, out coords)) { return; }
                string[] bits = run.args.SplitSpaces();

                if (bits.Length != 5) { run.Error("setdeathrespawn: You must provide x, y, z, yaw, and pitch"); return; }

                int yaw = -1;
                int pitch = -1;
                if (!CommandParser.GetInt(run.p, bits[3], "yaw", ref yaw)) { return; }
                if (!CommandParser.GetInt(run.p, bits[4], "pitch", ref pitch)) { return; }

                //Orientation.DegreesToPacked

                run.p.useCheckpointSpawn = true;

                run.p.checkpointX = (ushort)coords.X;
                run.p.checkpointY = (ushort)coords.Y;
                run.p.checkpointZ = (ushort)coords.Z;

                run.p.checkpointY++; //Set to "head" block"

                run.p.checkpointRotX = Orientation.DegreesToPacked(yaw); //yaw
                run.p.checkpointRotY = Orientation.DegreesToPacked(pitch); //pitch
            }
        }
        public class AllowMBRepeat : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "",
                "    Allows the next walk-through MB to be triggered, even if it's the same as the previously touched MB.",
            }; } }

            public override string name { get { return "allowmbrepeat"; } }

            public override void Behavior(ScriptRunner run) {
                run.allowMBrepeat = true;
            }
        }

        public class Reply : ScriptAction {
            public override Cat cat { get { return Cat.Messages | Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[option number]|[text shown to player]|[#label to call if chosen]",
                "    Sets up a reply option, which can be chosen by the player by typing [option number] in chat",
                "    For example:",
                "-       reply 1|You: Sure thing.|#replyYes",
                "-       reply 2|You: No thanks.|#replyNo",
                "-       reply 3|You: Can you elaborate?|#replyElaborate",
                "    After these actions happen, saying \"1\" will call #replyYes, and so on.",
                "    The maximum amount of replies you can setup at once is 6.",
                "    !!! However !!!, it is recommended not to use 4, 5, 6, because they appear at the top of the screen where they are hard to find and read",
                "    (especially if the sky is bright).",
                "    Hot tip: use the freeze action if you want to force the player to choose before moving on.",
                "reply clear",
                "    Clears all current replies from being visible and useable (this includes silent replies)",
            }; } }

            public override string name { get { return "reply"; } }

            public override void Behavior(ScriptRunner run) {
                run.DoReply(true);
            }
        }
        public class ReplySilent : ScriptAction {
            public override Cat cat { get { return Cat.Messages | Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "",
                "    Identical to reply, with two exceptions:",
                "        Does not notify the player that they should choose a response",
                "        Does not remind the player to choose a response if they chat while silent replies are active.",
                "replysilent clear",
                "    Clears all current replies from being visible and useable (this includes non-silent replies)",
            }; } }

            public override string name { get { return "replysilent"; } }

            public override void Behavior(ScriptRunner run) {
                run.DoReply(false);
            }
        }

        public abstract class CommandShortcut : ScriptAction {
            public override string[] documentation { get { return new string[] {
                "[args]",
                "    Shortcut for \"cmd " + name + " [args]\". See /help " + name + " for more info.",
                "    Has faster performance than calling the command with the cmd Action.",
            }; } }

            public override void Behavior(ScriptRunner run) {
                run.DoCmdNoPermChecks(cmd, run.args);
            }

            protected abstract Command cmd { get; }
        }
        public class TempBlock : CommandShortcut {
            public override Cat cat { get { return Cat.World; } }
            public override string name { get { return "tempblock"; } }

            protected override Command cmd { get { return Core.tempBlockCmd; } }
        }
        public class TempChunk : CommandShortcut {
            public override Cat cat { get { return Cat.World; } }
            public override string name { get { return "tempchunk"; } }

            protected override Command cmd { get { return Core.tempChunkCmd; } }
        }
        public class Boost : CommandShortcut {
            public override Cat cat { get { return Cat.Player; } }
            public override string name { get { return "boost"; } }

            protected override Command cmd { get { return Core.boostCmd; } }
        }
        public class Effect : CommandShortcut {
            public override Cat cat { get { return Cat.World; } }
            public override string name { get { return "effect"; } }

            protected override Command cmd { get { return Core.effectCmd; } }
        }

        public class Reach : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[distance]",
                "    Temporarily sets the player's reach distance, in blocks.",
                "    A change in MOTD will reset this. For example, switching maps, switching zones, being frozen or unfrozen.",
            }; } }

            public override string name { get { return "reach"; } }

            public override void Behavior(ScriptRunner run) {
                double dist = 0;
                if (!GetDoubleRawOrVal(run, run.cmdName, out dist)) { return; }

                int packedDist = (int)(dist * 32);
                if (packedDist > short.MaxValue) { run.Error("Reach of \"{0}\", is too long. Max is 1023 blocks.", dist); return; }

                run.p.Send(Packet.ClickDistance((short)packedDist));
            }
        }

        public class SetBlockID : ScriptAction {
            public override Cat cat { get { return Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [block coordinates]",
                "    Sets the value of [package] to the ID of the block at the given [block coordinates]",
                "    IMPORTANT: this action does *not* see blocks that have been changed with tempblock or tempchunk!",
                "    It only gets the ID of the block that was there in the original map.",
                "    The ID of the block retrieved is the same as the ID of the block *clientside*, meaning something like hot_lava will be read as \"11\" from setblockid.",
            }; } }

            public override string name { get { return "setblockid"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.SplitSpaces(4);
                if (bits.Length < 4) {
                    run.Error("You need to specify a package and x y z coordinates of the block to retrieve the ID of.");
                    return;
                }
                string packageName = bits[0];

                Vec3S32 coords = new Vec3S32();
                if (!CommandParser.GetCoords(run.p, bits, 1, ref coords)) { run.ErrorAbove(); }
                run.SetString(packageName, ClientBlockID(run.p.level.GetBlock((ushort)coords.X, (ushort)coords.Y, (ushort)coords.Z)).ToString());
            }
            public static BlockID ClientBlockID(BlockID serverBlockID) {
                return Block.ToRaw(Block.Convert(serverBlockID));
            }
        }

        public class SetBlockMessage : ScriptAction {
            public override Cat cat { get { return Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [block coordinates]",
                "    Sets the value of [package] to the message of the message block at the given [block coordinates] (or nothing if no message exists)",
            }; } }

            public override string name { get { return "setblockmessage"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.SplitSpaces(4);
                if (bits.Length < 4) {
                    run.Error("You need to specify a package and x y z coordinates of the block to retrieve the message of.");
                    return;
                }
                string packageName = bits[0];

                Vec3S32 coords = new Vec3S32();
                if (!CommandParser.GetCoords(run.p, bits, 1, ref coords)) { run.ErrorAbove(); }
                string message = null;
                if (MessageBlock.ExistsInDB(run.startingLevel.MapName)) {
                    message = MessageBlock.Get(run.startingLevel.name, (ushort)coords.X, (ushort)coords.Y, (ushort)coords.Z);
                }
                if (message == null) { message = ""; }
                run.SetString(packageName, message);
            }
        }

        public class GetZoneMOTD : ScriptAction {
            public override Cat cat { get { return Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] <zone name>",
                "    Sets the value of [package] to the to the MOTD of the zone with name [zone name]",
                "    IMPORTANT: this action does *not* see MOTD changes caused by motd!",
                "    It only gets the MOTD of the zone that was there in the original map.",
                "    Leaving the second argument empty will give you the MOTD of the level instead.",
            }; } }

            public override string name { get { return "getzonemotd"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.SplitSpaces();
                if (bits.Length > 2) {
                    run.Error("You only need to specify a package and the name of the zone to retrieve the MOTD of. Usage: setzonemotd [package] [zone name]");
                    return;
                }
                string packageName = bits[0];
                if (packageName == "") {
                    run.Error("You need to specify a package and the name of the zone to retrieve the MOTD of. Usage: setzonemotd [package] [zone name]");
                    return;
                }
                if (bits.Length == 1 || bits[1].Length == 0) {
                    run.SetString(packageName, run.p.level.Config.MOTD != "ignore" ? run.p.level.Config.MOTD : "");
                    return;
                }
                string zoneName = bits[1];
                Zone[] zones = run.p.level.Zones.Items;
                for (int i = 0; i < zones.Length; i++) {
                    if (zones[i].Config.Name == zoneName) {
                        run.SetString(packageName, zones[i].Config.MOTD != "ignore" ? zones[i].Config.MOTD : "");
                        return;
                    }
                }
                run.Error("Unknown zone \"" + zoneName + "\".");
            }
        }

        public class DefineHotkey : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[input args]|[key name]|<list of space separated modifiers>",
                "    This feature allows the player to run the #input label by pressing a key.",
                "    [input args] will be sent as an automatic command /input [input args]",
                "    [key name] must match a key name from the LWJGL keycode specification.",
                "    You can find the names here: "+Core.KeyCodeDocsURL+"",
                "    <list of space separated modifiers> is optional and can be any combination of \"ctrl\" \"shift\" \"alt\" and \"async\"",
                "    async is a unique modifier that doesn't change what keys must be pressed, but allows the input to run repeatedly before the previous input is finished.",
                "    async will call the label #inputAsync instead of the label #input.",
                "    For example:",
                "-       definehotkey lose|L",
                "        If the player presses the L key, the script will run #input with runArg1 as \"lose\"",
                "-       definehotkey superjump wow|EQUALS|ctrl shift",
                "        If the player presses the equals key while holding ctrl and shift, the script will run #input with runArg1 as \"superjump\" and runArg2 as \"wow\"",
                "    See \"special labels section\" for more information on how the special label #input works.",
                "    IMPORTANT: for technical reasons, underscore will always be converted to space in the hotkey args,",
                "               so you cannot rely on checking for underscores in the runArgs it sends to #input because they will be spaces.",
            }; } }

            public override string name { get { return "definehotkey"; } }

            public override void Behavior(ScriptRunner run) {
                // definehotkey [input args]|[key name]|<list of space separated modifiers>
                // definehotkey this is put into slash input!|equals|alt shift

                string[] bits = run.args.Split(ScriptRunner.pipeChar);
                if (bits.Length < 2) { run.Error("Not enough arguments to define a hotkey: \"" + run.args + "\"."); return; }

                string action = bits[0];
                int keyCode = Hotkeys.GetKeyCode(run.p, bits[1]);
                if (keyCode == 0) { run.ErrorAbove(); return; }
                string modifierArgs = bits.Length > 2 ? bits[2].ToLower() : "";
                byte modifiers = Hotkeys.GetModifiers(modifierArgs);
                bool repeatable = modifierArgs.Contains("async");


                string fullAction = Hotkeys.FullAction(action, repeatable);
                if (fullAction.Length > NetUtils.StringSize) {
                    run.Error("The hotkey that script is trying to send (&e{0}&S) is &e{1}&S characters long, but can only be &a{2}&S at most.",
                        fullAction, fullAction.Length, NetUtils.StringSize);
                    run.p.Message("You can remove &a{0}&S or more characters to fix this error.", fullAction.Length - NetUtils.StringSize);
                    return;
                }
                run.scriptData.hotkeys.Define(action, fullAction, keyCode, modifiers);
            }
        }
        public class UndefineHotkey : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[key name]|<list of space separated modifiers> ",
                "    This Action compliments definehotkey by allowing you to remove hotkeys.",
                "    Note that you must include matching modifiers to undefine a hotkey that has those modifiers.",
                "    For example:",
                "        undefinehotkey L",
                "        undefinehotkey L|shift",
                "        If you have L and L with shift defined, you must also undefine L and L with shift to remove everything from the L key.",
                "    As a final note, all defined hotkeys are removed when the player switches maps, so undefining is not required if you want them to stay for the duration of the map.",
            }; } }

            public override string name { get { return "undefinehotkey"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.Split(ScriptRunner.pipeChar);
                int keyCode = Hotkeys.GetKeyCode(run.p, bits[0]);
                if (keyCode == 0) { run.ErrorAbove(); return; }

                byte modifiers = 0;
                if (bits.Length > 1) {
                    string modifierArgs = bits[1];
                    modifiers = Hotkeys.GetModifiers(modifierArgs);
                }
                run.scriptData.hotkeys.Undefine(keyCode, modifiers);
            }
        }

        public class PlaceBlock : ScriptAction {
            public override Cat cat { get { return Cat.World; } }
            public override string[] documentation { get { return new string[] {
                "[block] [block coordinates]",
                "    Used to place blocks in the map.",
                "    Unlike tempblock, these are permanently placed just like editing the map for real, so caution should be taken when using this Action.",
                "    ANYONE who runs the script in your map can potentially place blocks if the script runs this Action.",
            }; } }

            public override string name { get { return "placeblock"; } }

            static protected bool CanUse(ScriptRunner run, BlockID block) {
                if (!MCGalaxy.Group.GuestRank.CanPlace[block]) {
                    string blockName = Block.GetName(run.p, block);
                    run.Error("Rank {0} &Sis not allowed to use block \"{1}\". Therefore, script cannot place it.",
                        MCGalaxy.Group.GuestRank.ColoredName, blockName);
                    return false;
                }
                return true;
            }
            static protected bool CanPlace(ScriptRunner run, BlockID block, Vec3S32 coords) {
                if (!CanUse(run, block)) return false;
                BlockID deleted = run.startingLevel.GetBlock((ushort)coords.X, (ushort)coords.Y, (ushort)coords.Z);
                if (!MCGalaxy.Group.GuestRank.CanDelete[deleted]) {
                    string blockName = Block.GetName(run.p, deleted);
                    run.Error("Rank {0} &Sis not allowed to delete block \"{1}\". Therefore, script cannot replace it.",
                        MCGalaxy.Group.GuestRank.ColoredName, blockName);
                    return false;
                }
                return true;
            }
            static protected void Place(ScriptRunner run, BlockID block, ref Vec3S32 coords) {
                coords = run.startingLevel.ClampPos(coords);
                run.startingLevel.SetBlock((ushort)coords.X, (ushort)coords.Y, (ushort)coords.Z, block);
                run.startingLevel.BroadcastChange((ushort)coords.X, (ushort)coords.Y, (ushort)coords.Z, block);
            }
            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.SplitSpaces();
                Vec3S32 coords = new Vec3S32();
                if (bits.Length < 4) { run.Error("Not enough arguments for {0}", name); return; }
                if (!CommandParser.GetCoords(run.p, bits, 1, ref coords)) { run.ErrorAbove(); return; }

                BlockID block;
                if (!CommandParser.GetBlock(run.p, bits[0], out block)) { return; }

                if (!CanPlace(run, block, coords)) { return; }
                Place(run, block, ref coords);
            }
        }

        public class PlaceMessageBlock : PlaceBlock {
            /// <summary>
            /// For methods copy pasted from MCGalaxy's MessageBlock that are not currently public
            /// </summary>
            private static class MB {
                // copied basically 1:1 from MCGalaxy/Blocks/Extended/MessageBlock.cs
                // because MCGalaxy doesnt expose MessageBlock.GetParts as public
                static readonly string[] sep = new string[] { " |/" };
                static readonly List<string> empty = new List<string>();
                static List<string> GetMessageBlockParts(string message, out string text) {
                    if (message.IndexOf('|') == -1) return ParseSingle(message, out text);

                    string[] parts = message.Split(sep, StringSplitOptions.RemoveEmptyEntries);
                    List<string> cmds = ParseSingle(parts[0], out text);
                    if (parts.Length == 1) return cmds;

                    if (text != null) cmds = new List<string>();
                    for (int i = 1; i < parts.Length; i++)
                        cmds.Add(parts[i]);
                    return cmds;
                }
                // also copied 
                static List<string> ParseSingle(string message, out string text) {
                    bool isCommand = false;
                    if (message[0] == '/') {
                        if (!message.StartsWith("//")) {
                            isCommand = true;
                        }
                        message = message.Substring(1);
                    }

                    if (isCommand) {
                        text = null; return new List<string>() { message };
                    } else {
                        text = message; return empty;
                    }
                }
                /// <summary>
                /// From CmdMessageBlock
                /// </summary>
                public static bool IsMBBlock(Level lvl, BlockID block) {
                    return lvl.Props[block].IsMessageBlock;
                }
                public static bool AllowedInMB(ScriptRunner run, string MBcontents) {
                    string _;
                    List<string> cmdstrs = GetMessageBlockParts(MBcontents, out _);
                    foreach (string cmdstr in cmdstrs) {
                        string[] parts = cmdstr.SplitSpaces(2);
                        string cmdName = parts[0], cmdArgs = "";
                        Command.Search(ref cmdName, ref cmdArgs);

                        Command cmd = Command.Find(cmdName);
                        if (cmd == null) {
                            run.Error("Unknown command \"{0}\" cannot be used in a messageblock.", cmdName);
                            return false;
                        }
                        if (!run.CheckCommandPerms(cmd)) { return false; }
                    }
                    return true;
                }
            }

            public override Cat cat { get { return Cat.World; } }
            public override string[] documentation { get { return new string[] {
                "[block] [block coordinates] <message>",
                "    Used to place message blocks in the map.",
                "    Like placeblock, these are permanently placed just like editing the map for real, so caution should be taken when using this Action.",
                "    If no message is provided, this places a normal block and removes the message at the coordinates specified.",
            }; } }

            public override string name { get { return "placemessageblock"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.Trim().SplitSpaces(5);
                Vec3S32 coords = new Vec3S32();
                if (bits.Length < 4) { run.Error("Not enough arguments for {0}", name); return; }
                if (!CommandParser.GetCoords(run.p, bits, 1, ref coords)) { run.ErrorAbove(); return; }

                string MBcontents = null;

                if (bits.Length == 5) {
                    MBcontents = bits[4];
                    if (!MB.AllowedInMB(run, MBcontents)) { return; }
                }

                BlockID block;
                if (!CommandParser.GetBlock(run.p, bits[0], out block)) { return; }

                //Only filter to builtin MBs if a message block is being placed
                if (MBcontents != null) {
                    bits[0] = bits[0].ToLower();
                    switch (bits[0]) {
                        case "white":
                            block = Block.MB_White;
                            break;
                        case "black":
                            block = Block.MB_Black;
                            break;
                        case "air":
                            block = Block.MB_Air;
                            break;
                        case "water":
                            block = Block.MB_Water;
                            break;
                        case "lava":
                            block = Block.MB_Lava;
                            break;
                    }
                }

                //User is about to commit an error that's hard to diagnose, nip it in the bud
                if (MBcontents != null && !MB.IsMBBlock(run.startingLevel, block)) {
                    string blockName = Block.GetName(run.p, block);
                    run.Error("\"{0}\" cannot be used as a message block. Therefore, a message cannot be placed in it.", blockName);
                    return;
                }

                if (!CanPlace(run, block, coords)) { return; }
                Place(run, block, ref coords);

                if (MBcontents != null) {
                    MessageBlock.Set(run.startingLevel.name, (ushort)coords.X, (ushort)coords.Y, (ushort)coords.Z, MBcontents);
                } else {
                    MessageBlock.Delete(run.startingLevel.name, (ushort)coords.X, (ushort)coords.Y, (ushort)coords.Z);
                }
            }
        }

        public class ChangeModel : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "<model>",
                "    This Action allows you to temporarily change what model people have for the current world.",
                "    Run this Action with no arguments to set the player's model back to what it was before.",
                "    This Action only works if the MOTD of the level has one or more models forced with model=[something]",
                "    The model given does not need to be in the MOTD.",
            }; } }

            public override string name { get { return "changemodel"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdName == "") {
                    if (run.scriptData.prevModel != null) {
                        run.p.UpdateModel(run.scriptData.prevModel);
                    }
                    return;
                }
                string[] models = GetLockedModels(run.p.GetMotd());
                if (models == null) {
                    //run.p.Message("&cchangemodel Action is only allowed when you specify model= in map MOTD.");
                    return;
                }
                //don't let them change twice to same model otherwise revert doesnt work
                if (run.p.Model.CaselessEq(run.cmdName)) { return; }

                run.scriptData.prevModel = run.p.Model;

                run.p.UpdateModel(run.cmdName);
            }

            // copy pasted from lockedmodel.cs plugin
            static char[] splitChars = new char[] { ',' };
            static string[] GetLockedModels(string motd) {
                // Does the motd have 'model=' in it?
                int index = motd.IndexOf("model=");
                if (index == -1) return null;
                motd = motd.Substring(index + "model=".Length);

                // Get the single word after 'model='
                if (motd.IndexOf(' ') >= 0)
                    motd = motd.Substring(0, motd.IndexOf(' '));

                // Is there an actual word after 'model='?
                if (motd.Length == 0) return null;
                return motd.Split(splitChars);
            }
        }
        public class ChangeSkin : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "<skin>",
                "    This Action allows you to temporarily change what skin someone has for the current world. Other players will be able to see it as well.",
                "    Run this Action with no arguments to set the player's skin back to what it was before.",
            }; } }

            public override string name { get { return "changeskin"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdName == "") {
                    run.scriptData.RevertSkin(true);
                    return;
                }

                string rawName = run.p.name.RemoveLastPlus();
                string skin = HttpUtil.FilterSkin(run.p, run.cmdName, rawName);
                if (skin == null) return;

                if (run.scriptData.prevSkin == null) run.scriptData.prevSkin = run.p.SkinName;

                SetSkin(run.p, run.cmdName);
            }

            //Stripped down PlayerActions.SetSkin (no perma-save)
            public static void SetSkin(Player who, string skin) {
                who.SkinName = skin;
                Entities.GlobalRespawn(who);
            }
        }

        public class Award : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[award]",
                "    Gives the player [award]",
            }; } }

            public override string name { get { return "award"; } }

            public override void Behavior(ScriptRunner run) {
                if (!run.perms.canGiveAwards) { run.p.Message("&WThe award action is not available in OS scripts."); return; }
                Naward.GiveTo(run.p, run.args);
            }
        }

        public class SetSplit : ScriptAction {
            public override Cat cat { get { return Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] <splitter>",
                "    Copies the contents of [package], then splits them up into a new set of packages such that",
                "-       set myPackage Hey",
                "-       setsplit myPackage",
                "    gives you:",
                "        myPackage[0] = H",
                "        myPackage[1] = e",
                "        myPackage[2] = y",
                "        myPackage.Length = 3",
                "    <splitter> is optional and determines what character(s) the package is split up by. You can use quotes to specify a space.",
                "    For example:",
                "-       set mySentence Good morning!",
                "-       setsplit mySentence \" \"",
                "    gives you:",
                "        mySentence[0] = Good",
                "        mySentence[1] = morning!",
                "        mySentence.Length = 2",
            }; } }

            public override string name { get { return "setsplit"; } }

            protected void _Behavior(ScriptRunner run, bool setArray) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string str = run.cmdName;
                System.Func<int, string> index = (i) => {
                    return String.Format("{0}[{1}]", str, i.ToString());
                };

                string value = run.GetString(str);

                if (run.cmdArgs == "") {
                    run.SetString(str + ".Length", value.Length.ToString());

                    if (!setArray) { return; }
                    for (int i = 0; i < value.Length; i++) {
                        run.SetString(index(i), value[i].ToString());
                    }
                    return;
                }

                string[] separator = new string[] { ScriptRunner.EscapeQuotes(run.cmdArgs) };

                string[] split = value.Split(separator, StringSplitOptions.RemoveEmptyEntries);

                run.SetString(str + ".Length", split.Length.ToString());

                if (!setArray) { return; }
                for (int i = 0; i < split.Length; i++) {
                    run.SetString(index(i), split[i]);
                }
            }
            public override void Behavior(ScriptRunner run) {
                _Behavior(run, true);
            }
        }
        public class SetLength : SetSplit {
            public override Cat cat { get { return Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] <splitter>",
                "    Like setsplit, but just inserts the resulting length into [package].Length",
                "    This is useful if you want to get the length of a string without wasting the memory",
                "    and performance incurred by setsplit",
            }; } }

            public override string name { get { return "setlength"; } }

            public override void Behavior(ScriptRunner run) {
                _Behavior(run, false);
            }
        }

        public class SetSimilarity : ScriptAction {
            public override Cat cat { get { return Cat.Messages | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package] [phrase A] [phrase B]",
                "    Calculates the similarity of [phrase A] and [phrase B] and inserts the result into [package]",
                "    The similarity ranges from 0 to 1 where 0 means no similarity and 1 means identical.",
                "    The comparison is case-insensitive. For example, AAA and aaa will have a similarity of 1.",
                "    Non alphanumeric characters will be ignored when calculating similarity.",
                "    Each phrase may be:",
                "    - a package name. The value of that package is compared.",
                "    - a quote-enclosed literal phrase or word in which spaces are allowed. The characters inside the quotes are compared.",
                "    For example",
                "-       setsimilarity sim runArg1 curPassword",
                "-       setsimilarity sim runArg1 \"Thanks spiders 10\"",
                "-       setsimilarity sim \"test 1\" \"test 2\"",
            }; } }

            public override string name { get { return "setsimilarity"; } }

            public override void Behavior(ScriptRunner run) {
                string setee = run.cmdName;
                if (run.cmdArgs == "") {
                    run.Error("Not enough arguments provided for {0}", name); return;
                }
                List<StringUtils.Token> tokens = StringUtils.SplitQuotes(run.cmdArgs);
                if (tokens.Count < 2) {
                    run.Error("Not enough arguments provided for {0}", name); return;
                }
                if (tokens.Count > 2) {
                    run.Error("Too many arguments provided for {0}. Double check your usage of quotes to ensure valid pairs.", name); return;
                }
                string phraseA = tokens[0].literal ? tokens[0].value : run.GetString(tokens[0].value);
                string phraseB = tokens[1].literal ? tokens[1].value : run.GetString(tokens[1].value);
                run.p.Message("phraseA is {0} phraseB is {1}", phraseA, phraseB);
                run.SetString(setee, StringUtils.CalculateSimilarity(phraseA.StripPunctuation(), phraseB.StripPunctuation()).ToString());
            }
        }

        public class SetDirVector : ScriptAction {
            public override Cat cat { get { return Cat.Math | Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[xPackage] [yPackage] [zPackage] [yaw number or package] [pitch number or package]",
                "    Sets the value of x y and z packges to a 3D direction vector based on yaw and pitch in degrees.",
                "    You can use this to get a direction (e.g. for /boost) based on where the player is looking if you use playerYaw and playerPitch packages as yaw and pitch.",
            }; } }

            public override string name { get { return "setdirvector"; } }

            public override void Behavior(ScriptRunner run) {
                string[] argBits = run.args.SplitSpaces();
                if (argBits.Length < 5) { run.Error("Not enough arguments for setdirvector (expected 5)"); return; }
                string xResult = argBits[0];
                string yResult = argBits[1];
                string zResult = argBits[2];
                double yaw;
                if (!GetDoubleRawOrVal(run, argBits[3], out yaw)) { return; }
                double pitch;
                if (!GetDoubleRawOrVal(run, argBits[4], out pitch)) { return; }
                double yawRad = yaw * (Math.PI / 180.0f);
                double pitchRad = pitch * (Math.PI / 180.0f);

                Vec3F32 dir = GetDirVector(yawRad, pitchRad);
                run.SetString(xResult, dir.X.ToString(doubleToFourDecimalPlaces));
                run.SetString(yResult, dir.Y.ToString(doubleToFourDecimalPlaces));
                run.SetString(zResult, dir.Z.ToString(doubleToFourDecimalPlaces));
            }
            const string doubleToFourDecimalPlaces = "0.#####";

            //copy pasted from DirUtils.cs. why have you abandoned me Unk
            static Vec3F32 GetDirVector(double yaw, double pitch) {
                double x = Math.Sin(yaw) * Math.Cos(pitch);
                double y = -Math.Sin(pitch);
                double z = -Math.Cos(yaw) * Math.Cos(pitch);
                return new Vec3F32((float)x, (float)y, (float)z);
            }
        }
        public class SetStrIndexOf : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [string]",
                "    Finds the first zero-based index instance of the string in the package and sets that to [package].IndexOf. If none is found, it's set to -1.",
                "    For example:",
                "        set someString abc zbc",
                "        setstrindexof someString bc",
                "        someString.IndexOf = 1",
            }; } }

            public override string name { get { return "setstrindexof"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string package = run.cmdName;
                string str = run.GetString(package);
                string substr = run.cmdArgs;

                run.SetString(package + ".IndexOf", str.IndexOf(substr).ToString());
            }
        }
        public class SetStrLastIndexOf : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [string]",
                "    Finds the last zero-based index instance of the string in the package and sets that to [package].IndexOf. If none is found, it's set to -1.",
                "    For example:",
                "        set someString abc zbc",
                "        setstrlastindexof someString bc",
                "        someString.IndexOf = 5",
            }; } }

            public override string name { get { return "setstrlastindexof"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string package = run.cmdName;
                string str = run.GetString(package);
                string substr = run.cmdArgs;

                run.SetString(package + ".IndexOf", str.LastIndexOf(substr).ToString());
            }
        }
        public class SetStrRemove : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [string]",
                "    Removes the first instance of [string] from [package]. If [string] is not contained in [package], nothing happens.",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrremove someString day",
                "        someString = \"Every thing\"",
            }; } }

            public override string name { get { return "setstrremove"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                if (run.cmdArgs == "") { return; }
                string package = run.cmdName;
                string str = run.GetString(package);
                string substr = run.cmdArgs;
                int indexOf = str.IndexOf(substr);
                if (indexOf < 0) { return; }

                run.SetString(package, str.Remove(indexOf, substr.Length));
            }
        }
        public class SetStrStartsWith : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [string]",
                "    Sets [package].StartsWith to true [package] starts with [string], otherwise sets it to false.",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrstartswith someString Every",
                "        someString.StartsWith = \"true\"",
            }; } }

            public override string name { get { return "setstrstartswith"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string package = run.cmdName;
                string str = run.GetString(package);
                string substr = run.cmdArgs;

                if (str.StartsWith(substr)) {
                    run.SetString(package + ".StartsWith", "true");
                } else {
                    run.SetString(package + ".StartsWith", "false");
                }
            }
        }
        public class SetStrEndsWith : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [string]",
                "    Sets [package].EndsWith to true [package] starts with [string], otherwise sets it to false.",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrstartswith someString thing",
                "        someString.EndsWith = \"true\"",
            }; } }

            public override string name { get { return "setstrendswith"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string package = run.cmdName;
                string str = run.GetString(package);
                string substr = run.cmdArgs;

                if (str.EndsWith(substr)) {
                    run.SetString(package + ".EndsWith", "true");
                } else {
                    run.SetString(package + ".EndsWith", "false");
                }
            }
        }
        public class SetStrUpper : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package]",
                "    Sets [package] to uppercase.",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrupper someString",
                "        someString = \"EVERYDAY THING\"",
            }; } }

            public override string name { get { return "setstrupper"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string package = run.cmdName;
                string str = run.GetString(package);

                run.SetString(package, str.ToUpperInvariant());
            }
        }
        public class SetStrLower : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package]",
                "    Sets [package] to lowercase.",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrupper someString",
                "        someString = \"everyday thing\"",
            }; } }

            public override string name { get { return "setstrlower"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string package = run.cmdName;
                string str = run.GetString(package);

                run.SetString(package, str.ToLowerInvariant());
            }
        }
        public class SetStrInsert : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [start] [string]",
                "    Inserts [string] in [package] at the zero-based index [start].",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrinsert someString 3 WOW",
                "        someString = \"EveWOWryday thing\"",
            }; } }

            public override string name { get { return "setstrinsert"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdArgs == "") { run.Error("Not enough arguments for {0}", name); return; }

                string[] argBits = run.cmdArgs.SplitSpaces();
                string package = run.cmdName;
                string str = run.GetString(package);
                string substr = "";
                if (argBits.Length > 1) {
                    substr = run.cmdArgs.Remove(0, argBits[0].Length + 1); // Not including the index
                }
                
                int start;
                if (!NumberParser.TryParseInt(argBits[0], out start)) { run.Error("setstrinsert must receive an integer as the first input, got \"{0}\" instead.", argBits[0]); return; }
                if (start < 0) { run.Error("setstrinsert must receive a non-negative index, got {0} instead.", start.ToString()); return; }
                if (start > str.Length) { run.Error("setstrinsert must receive an index not bigger than the package's length ({0}), got {1} instead.", str.Length.ToString(), start.ToString()); return; }

                run.SetString(package, str.Insert(start, substr));
            }
        }
        public class SetStrSubstring : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [start] <length>",
                "    Gets the substring of [package] starting at the zero-based index [start] and going until the end or until a desired <length> and sets that to [package].Substring",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrsubstring someString 5 7",
                "        someString.Substring = \"day thi\"",
            }; } }

            public override string name { get { return "setstrsubstring"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdArgs == "") { run.Error("Not enough arguments for {0}", name); return; }

                string[] argBits = run.cmdArgs.SplitSpaces();
                string package = run.cmdName;
                string str = run.GetString(package);
                
                int start;
                if (!NumberParser.TryParseInt(argBits[0], out start)) { run.Error("setstrsubstring must receive an integer as the first input, got \"{0}\" instead.", argBits[0]); return; }
                if (start < 0) { run.Error("setstrsubstring must receive a non-negative index, got {0} instead.", start.ToString()); return; }
                if (start > str.Length) { run.Error("setstrsubstring must receive an index not bigger than the package's length ({0}), got {1} instead.", str.Length.ToString(), start.ToString()); return; }

                if (argBits.Length == 1) {
                    run.SetString(package + ".Substring", str.Substring(start));
                } else {
                    int length;
                    if (!NumberParser.TryParseInt(argBits[1], out length)) { run.Error("setstrsubstring must receive an integer as the second input, got \"{0}\" instead.", argBits[1]); return; }
                    if (length < 0) { run.Error("setstrsubstring must receive a non-negative length, got {0} instead.", length.ToString()); return; }
                    if (length > str.Length - start) { run.Error("setstrsubstring must receive an index not bigger than the package's remaining length ({0}), got {1} instead.", (str.Length - start).ToString(), length.ToString()); return; }
                    
                    run.SetString(package + ".Substring", str.Substring(start, length));
                }
            }
        }
        public class SetStrReverse : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package]",
                "    Reverses [package].",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrreverse someString",
                "        someString = \"gniht yadyrevE\"",
            }; } }

            public override string name { get { return "setstrreverse"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }
                string package = run.cmdName;
                string str = run.GetString(package);
                
                char[] charArray = str.ToCharArray();
                Array.Reverse(charArray);

                run.SetString(package, new string(charArray));
            }
        }
        public class SetStrBefore : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [string]",
                "    Gets the substring of [package], starting from the beginning and ending at the first instance [string], not including [string], and sets that to [package].Before.",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrbefore someString day",
                "        someString.Before = \"Every\"",
            }; } }

            public override string name { get { return "setstrbefore"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdArgs == "") { run.Error("Not enough arguments for {0}", name); return; }

                string package = run.cmdName;
                string str = run.GetString(package);
                string end = run.cmdArgs;
                int index = str.IndexOf(end);

                if (index == -1) { run.Error("setstrbefore requires that the delimiter is part of the string"); return; }

                run.SetString(package + ".Before", str.Substring(0, index));
            }
        }
        public class SetStrAfter : ScriptAction {
            public override Cat cat { get { return Cat.Packages | Cat.String; } }
            public override string[] documentation { get { return new string[] {
                "[package] [string]",
                "    Gets the substring of [package], starting from the first instance of [string], not including [string], going all the way to the end, and sets that to [package].After.",
                "    For example:",
                "        set someString Everyday thing",
                "        setstrafter someString day",
                "        someString.After = \" thing\"",
            }; } }

            public override string name { get { return "setstrafter"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdArgs == "") { run.Error("Not enough arguments for {0}", name); return; }

                string package = run.cmdName;
                string str = run.GetString(package);
                string begin = run.cmdArgs;
                int index = str.IndexOf(begin);

                if (index == -1) { run.Error("setstrafter requires that the delimiter is part of the string"); return; }

                run.SetString(package + ".After", str.Substring(index + begin.Length));
            }
        }
        public class SetIsNumber : ScriptAction {
            public override Cat cat { get { return Cat.Packages; } }
            public override string[] documentation { get { return new string[] {
                "[package]",
                "    If [package] is a number, set [package].IsNumber to true, otherwise set it to false.",
            }; } }

            public override string name { get { return "setisnumber"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args == "") { run.Error("Not enough arguments for {0}", name); return; }

                string package = run.cmdName;
                string str = run.GetString(package);
                double reallyUselessDoubleThatJustExistsToNotCauseErrors;
                
                if (NumberParser.TryParseDouble(str, out reallyUselessDoubleThatJustExistsToNotCauseErrors)) {
                    run.SetString(package + ".IsNumber", "true");
                } else {
                    run.SetString(package + ".IsNumber", "false");
                }
            }
        }
        public abstract class Event : ScriptAction {
            public override string[] documentation { get { throw new MemberAccessException(); } }
            public override string name { get { throw new MemberAccessException(); } }

            protected abstract SevGroup GetSevGroup(ScriptRunner run);
            public abstract Sevent.ThreadingType allowedThreadingTypes { get; }
            public virtual bool osAllowed { get { return true; } }
            public override void Behavior(ScriptRunner run) {
                if (!osAllowed && !run.perms.staffPermission) {
                    run.Error("Action {0} is not allowed in os scripts", name);
                    return;
                }
                string[] args = run.args.SplitSpaces(4);
                if (args.Length < 2) {
                    run.Error("Not enough args for Action {0}", name);
                    return;
                }

                Sevent.ThreadingType async;
                if (args[0] == "sync") {
                    async = Sevent.ThreadingType.Sync;
                } else if (args[0] == "async") {
                    async = Sevent.ThreadingType.Async;
                } else {
                    run.Error("The first argument for {0} must be either \"sync\" or \"async\".", name);
                    return;
                }
                if ((allowedThreadingTypes & async) == 0) { run.Error("async is not available for {0}", name); return; }

                string func = args[1];

                // clickevent
                // sync[0] register[1] #click[2] customArg[3]

                if (func == "register") {
                    if (args.Length < 3) { run.Error("You must provide a label to register for {0}", name); return; }
                    string label = args[2];

                    string stringArg = args.Length >= 4 ? args[3] : "";
                    object arg = null;
                    if (!ParseArg(run, stringArg, ref arg)) { return; }

                    Sevent sevent = new Sevent(run.startingLevel, run.perms, run.script.name, label, async, arg);
                    GetSevGroup(run).Register(sevent, async);
                    return;
                }
                if (func == "unregister") {
                    GetSevGroup(run).Unregister(async);
                    return;
                }
                run.Error("The second argument for {0} must be either \"register\" or \"unregister\".", name);
            }
            protected virtual bool ParseArg(ScriptRunner run, string stringArg, ref object arg) {
                return true;
            }
        }
        public class ClickEvent : Event {
            public override Cat cat { get { return Cat.Player_Events; } }
            public override string[] documentation { get { return new string[] {
                "[async or sync] register [#label]",
                "    Registers a label that will be called whenever the player clicks.",
                "    async means the label can be ran again before the previous event is finished running.",
                "    You can use a different label for both async or sync and they will both be called.",
                "    Only works when map buildable and deletable are OFF.",
                "    To get information about the player click, see the ClickEvent Packages section.",
                "clickevent [async or sync] unregister",
                "    Unregisteres the previously registered [label] for async or sync.",
                "    ---",
                "    IMPORTANT: Only one sync and async label may be registered at a time",
                "    Repeating the Action will simply replace whatever label may have been registered before.",
            }; } }

            public override string name { get { return "clickevent"; } }
            protected override SevGroup GetSevGroup(ScriptRunner run) { return run.scriptData.clickEvents; }
            public override Sevent.ThreadingType allowedThreadingTypes { get { return Sevent.ThreadingType.Both; } }
        }
        public class ChatEvent : Event {
            public override Cat cat { get { return Cat.Player_Events; } }
            public override string[] documentation { get { return new string[] {
                "sync register [#cancelLogic] [#onChat] [phrase]|<phrase2>|<etc>",
                "    This Action is not allowed in os scripts.",
                "    Registers two labels that will be called whenever the player chats.",
                "    [#cancelLogic] is used to determine if the chat message should be cancelled by setting \"cancelchat\" package to true.",
                "    [#cancelLogic] must contain no delays, otherwise the player will experience server lag.",
                "    [#onChat] will be called directly after [#cancelLogic] and may contain delay without issues.",
                "    [phrase] is the target phrase that the chat message will be compared to.",
                "    At minimum, two runArgs are passed to [#cancelLogic].",
                "    runArg1 is the chat message;",
                "    runArg2 and onward is a number between 0 and 1 that shows how closely the chat message caselessly equals the [phrase].",
                "    For example, passing phrases foo|bar will give runArg2 for how much the message matches foo and runArg3 for matches bar.",
                "chatevent sync unregister",
                "    Unregisters the previously registered chat event.",
                "    ---",
                "    IMPORTANT: Only one label may be registered at a time",
                "    Repeating the Action will simply replace whatever label may have been registered before.",
            }; } }

            public override string name { get { return "chatevent"; } }

            protected override SevGroup GetSevGroup(ScriptRunner run) { return run.scriptData.chatEvents; }
            public override Sevent.ThreadingType allowedThreadingTypes { get { return Sevent.ThreadingType.Sync; } }
            public override bool osAllowed { get { return false; } }
            protected override bool ParseArg(ScriptRunner run, string stringArg, ref object arg) {
                try {
                    arg = new ChatEventArgs(stringArg);
                    return true;
                } catch (ArgumentException e) {
                    run.Error(e.Message);
                    return false;
                }
            }
            public class ChatEventArgs {
                public readonly string onChatLabel;
                public readonly string[] phrases;
                public ChatEventArgs(string message) {
                    // #onChat thanks spiders|thank you spiders
                    string[] args = message.SplitSpaces(2);
                    if (args.Length != 2) { throw new ArgumentException("chatevent requires a label for cancel logic, a label for on chat, and one or more | separated target phrases"); }
                    onChatLabel = args[0];
                    phrases = args[1].Split(ScriptRunner.pipeChar);
                }
            }
        }
        public class ZoneChangedEvent : Event {
            public override Cat cat { get { return Cat.Player_Events; } }
            public override string[] documentation { get { return new string[] {
                "async register [#label]",
                "    Registers a label that will be called whenever the player changes zones (/help os plot).",
                "    runArg1 will be given the name of the zone that the player has newly entered",
                "zonechangedevent async unregister",
                "    Unregisteres the previously registered [label].",
                "    ---",
                "    IMPORTANT: Only one label may be registered at a time",
                "    Repeating the Action will simply replace whatever label may have been registered before.",
            }; } }

            public override string name { get { return "zonechangedevent"; } }
            protected override SevGroup GetSevGroup(ScriptRunner run) { return run.scriptData.zoneChangedEvents; }
            public override Sevent.ThreadingType allowedThreadingTypes { get { return Sevent.ThreadingType.Async; } }
        }
        public class CoordChangedEvent : Event {
            public override Cat cat { get { return Cat.Player_Events; } }
            public override string[] documentation { get { return new string[] {
                "[async or sync] register [#label]",
                "    Registers a label that will be called whenever the player's block coordinates change.",
                "    The coord that the player has changed to will be passed to MBCoords, MBX, MBY, MBZ.",
                "    async means the label can be ran again before the previous event is finished running.",
                "    You can use a different label for both async or sync and they will both be called.",
                "coordchangedevent [async or sync] unregister",
                "    Unregisteres the previously registered [label].",
                "    ---",
                "    IMPORTANT: Only one label may be registered at a time",
                "    Repeating the Action will simply replace whatever label may have been registered before.",
            }; } }

            public override string name { get { return "coordchangedevent"; } }
            protected override SevGroup GetSevGroup(ScriptRunner run) { return run.scriptData.coordChangedEvents; }
            public override Sevent.ThreadingType allowedThreadingTypes { get { return Sevent.ThreadingType.Both; } }
        }
        public class ClientActionEvent : Event {
            public override Cat cat { get { return Cat.Player_Events; } }
            public override string[] documentation { get { return new string[] {
                "[async or sync] register [#label]",
                "    Registers a label that will be called whenever the player performs various clientside actions.",
                "    async means the label can be ran again before the previous event is finished running.",
                "    You can use a different label for both async or sync and they will both be called.",
                "    To get information about the action, see the ClientActionEvent Packages section.",
                "clientactionevent [async or sync] unregister",
                "    Unregisteres the previously registered [label].",
                "    ---",
                "    IMPORTANT: Only one label may be registered at a time",
                "    Repeating the Action will simply replace whatever label may have been registered before.",
            }; } }

            public override string name { get { return "clientactionevent"; } }
            protected override SevGroup GetSevGroup(ScriptRunner run) { return run.scriptData.clientActionEvents; }
            public override Sevent.ThreadingType allowedThreadingTypes { get { return Sevent.ThreadingType.Both; } }
        }
        public class Error : ScriptAction {
            public override Cat cat { get { return Cat.Basic; } }
            public override string[] documentation { get { return new string[] {
                "[message]",
                "    Force the script to error with [message] as the reason.",
                "    This is intended to be called if data or args haven't been setup correctly",
                "    or if something happening was meant to be impossible.",
                "    This is more useful than a simple msg because errors provide trace information that",
                "    can help you debug where the issue came from.",
                "    Note that this will also terminate the script.",
            }; } }

            public override string name { get { return "error"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.args.Length == 0) {
                    run.Error("Action \"error\" was called with no specified reason.");
                    return;
                }
                run.Error("Custom error: {0}", run.args);
            }
        }
        public class Gui : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[option] [value]",
                "    Change properties of the player's gui to achieve cinematic effects.",
                "    Valid properties are:",
                "       crosshair [true/false]",
                "       hand [true/false]",
                "       hotbar [true/false]",
                "       barSize [decimal from 0 to 1]",
                "       barColor [hex color] <alpha>",
                "   Bar size works like widescreen or cutscene bars. You can use 1 to completely cover the screen.",
                "   <alpha> for bar color is an optional value from 0 to 1 that determines bar transparency.",
                "   0 means completely transparent and 1 means solid.",
                "gui reset",
                "    Resets the player's gui to default.",
            }; } }

            public static void ResetFor(Player p) {
                p.CinematicGui = new CinematicGui();
                p.Session.SendCinematicGui(p.CinematicGui);
            }
            public override string name { get { return "gui"; } }

            public override void Behavior(ScriptRunner run) {
                switch (run.cmdName.ToLower()) {
                    case "crosshair":
                        bool showCrosshair = false;
                        if (!CommandParser.GetBool(run.p, run.cmdArgs, ref showCrosshair)) {
                            run.ErrorAbove();
                            return;
                        }
                        run.p.CinematicGui.hideCrosshair = !showCrosshair;
                        break;
                    case "hand":
                        bool showHand = false;
                        if (!CommandParser.GetBool(run.p, run.cmdArgs, ref showHand)) {
                            run.ErrorAbove();
                            return;
                        }
                        run.p.CinematicGui.hideHand = !showHand;
                        break;
                    case "hotbar":
                        bool showHotbar = false;
                        if (!CommandParser.GetBool(run.p, run.cmdArgs, ref showHotbar)) {
                            run.ErrorAbove();
                            return;
                        }
                        run.p.CinematicGui.hideHotbar = !showHotbar;
                        break;
                    case "barsize":
                        float size = 0;
                        if (!CommandParser.GetReal(run.p, run.cmdArgs, "bar size", ref size)) {
                            run.ErrorAbove();
                            return;
                        }
                        run.p.CinematicGui.barSize = size;
                        break;
                    case "barcolor":
                        ColorDesc c;
                        string[] args = run.cmdArgs.SplitSpaces();
                        if (!Colors.TryParseHex(args[0], out c)) {
                            run.Error("&WInvalid hex color \"{0}\" for barcolor.", run.cmdArgs);
                            return;
                        }
                        if (args.Length > 1) {
                            float alpha = 0;
                            if (!CommandParser.GetReal(run.p, args[1], "bar color opaqueness", ref alpha)) {
                                run.ErrorAbove();
                                return;
                            }
                            //Bounds checking outside of the command parser to make script more lenient
                            //We want to be able to just send out-of-range values and it still works
                            if (alpha < 0) alpha = 0;
                            if (alpha > 1) alpha = 1;
                            c.A = (byte)(alpha * byte.MaxValue);
                        }
                        run.p.CinematicGui.barColor = c;
                        break;
                    case "reset":
                        ResetFor(run.p);
                        return; //ResetFor handles sending the packet
                    default:
                        run.Error("There is no gui option \"{0}\".", run.args);
                        break;
                }
                run.p.Session.SendCinematicGui(run.p.CinematicGui);
            }
        }

        public class HasPlugin : ScriptAction {
            public override Cat cat { get { return Cat.Plugins; } }
            public override string[] documentation { get { return new string[] {
                "[package]|[plugin name]|<version>",
                "    Checks if the player has [plugin name] and gives [package] a value of true if they have it, otherwise false.",
                "    <version> is optional. If a version is provided, the plugin must have that version or higher for [package] to be true.",
                "    For example, to check for chatsounds 3.13 or greater (cs3.13.0):",
                "-      hasplugin hasChatsounds|cs|3.13",
                "-      if hasChatsounds msg You have chatsounds plugin 3.13 or higher! Welcome.",
                "    Note that the version number is expected to come directly after the plugin name, without spaces.",
                "    For instance, if you would like to check for the \"Ponies v2.1\" plugin and version, the arguments should be as follows:",
                "-      hasplugin hasPonyPlugin|Ponies v|2.1",
            }; } }

            public override string name { get { return "hasplugin"; } }

            public static bool _HasPlugin(Player p, string plugin, Version minimum = null) {
                string app = p.Session.appName;
                //app = run.GetString("testclient");

                if (app == null) return false;

                if (minimum == null) {
                    return app.Contains(plugin);
                }

                //Groups[1] is the first set of parenthesis
                Match versionMatch = Regex.Match(app, @"" + Regex.Escape(plugin) + @"(\d+\.\d+)", RegexOptions.IgnoreCase);
                if (!versionMatch.Success) return false;

                Version version;
                if (!Version.TryParse(versionMatch.Groups[1].Value, out version)) return false;

                return version >= minimum;
            }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.Split(ScriptRunner.pipeChar);
                if (bits.Length < 2) {
                    run.Error("You must provide arguments for the package name to store the resulting boolean into and the name of the plugin to try to find.");
                    return;
                }

                string outBooleanPackageName = bits[0];
                string pluginName = ScriptRunner.EscapeQuotes(bits[1]);
                if (!pluginName.StartsWith(" ")) pluginName = " " + pluginName;

                string minVersionString = bits.Length > 2 ? bits[2] : null;

                Version minVersion;
                if (minVersionString == null) {
                    minVersion = null;
                } else {
                    if (!Version.TryParse(minVersionString, out minVersion)) {
                        run.Error("The minimum version you provided \"{0}\" could not be parsed as a version.", minVersionString);
                        return;
                    }
                }

                bool result = _HasPlugin(run.p, pluginName, minVersion);
                run.SetString(outBooleanPackageName, result ? "true" : "false");
            }
        }
        public class ChangeTexture : ScriptAction {
            public override Cat cat { get { return Cat.World; } }
            public override string[] documentation { get { return new string[] {
                "<url>",
                "    Sends a texture for the player who runs the script",
                "    If no url is provided, resets back to server-side texture.",
            }; } }

            public override string name { get { return "changetexture"; } }
            public override void Behavior(ScriptRunner run) {
                run.scriptData.env.ChangeTexture(run);
            }
        }

        public class SetHotbar : PlaceBlock {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "[Block] [slot]",
                "    Places [block] in the player's hotbar at [slot].",
                "    [slot] may range from 0 to 9.",
            }; } }
            public override string name { get { return "sethotbar"; } }

            public override void Behavior(ScriptRunner run) {
                string[] bits = run.args.SplitSpaces();
                if (bits.Length < 2) { run.Error("Not enough arguments for {0}", name); return; }

                BlockID block;
                byte slot = 0;

                if (!CommandParser.GetBlock(run.p, bits[0], out block)) { run.ErrorAbove(); return; }
                if (!CommandParser.GetByte(run.p, bits[1], "Hotbar slot", ref slot)) { run.ErrorAbove(); return; }
                if (Block.IsPhysicsType(block)) { run.Error("Cannot place physics blocks in hotbar."); return; }

                if (!CanUse(run, block)) return;
                if (!run.p.Supports(CpeExt.SetHotbar)) return;
                run.p.Send(Packet.SetHotbar(Block.ToRaw(block), (byte)slot, run.p.Session.hasExtBlocks));
            }
        }
        public class Inventory : ScriptAction {
            public override Cat cat { get { return Cat.Player; } }
            public override string[] documentation { get { return new string[] {
                "toggle [true/false]",
                "    Opens or closes the player's inventory.",
                "inventory order [Block] [order]",
                "    Moves [block] in the inventory to the [order] specified.",
                "    Use 0 order to hide a block.",
                "inventory clear",
                "    Hides all blocks in the inventory.",
                "inventory reset",
                "    Reset order to normal for the whole inventpry.",
            }; } }
            public override string name { get { return "inventory"; } }

            public override void Behavior(ScriptRunner run) {
                if (run.cmdName.CaselessEq("toggle")) { Toggle(run); return; }
                if (run.cmdName.CaselessEq("order"))  {  Order(run); return; }
                if (run.cmdName.CaselessEq("clear"))  {  Clear(run); return; }
                if (run.cmdName.CaselessEq("reset"))  {  Reset(run); return; }
                run.Error("There is no Action inventory command \"{0}\"", run.cmdName);
            }
            void Toggle(ScriptRunner run) {
                if (run.cmdArgs.Length == 0) { run.Error("You must provide a bool value for inventory toggle"); return; }
                bool toggle = false;
                if (!CommandParser.GetBool(run.p, run.cmdArgs, ref toggle)) { run.ErrorAbove(); return; }
                run.p.Session.SendToggleBlockList(toggle);
            }
            void Order(ScriptRunner run) {
                string[] bits = run.cmdArgs.SplitSpaces();
                if (bits.Length < 2) { run.Error("Not enough arguments for {0} order", name); return; }

                BlockID block;
                ushort order = 0;

                if (!CommandParser.GetBlock(run.p, bits[0], out block)) { run.ErrorAbove(); return; }
                if (block == Block.Air) { run.Error("Cannot reorder air block."); return; }
                if (!CommandParser.GetUShort(run.p, bits[1], "Hotbar slot", ref order, 0, Block.MaxRaw)) { run.ErrorAbove(); return; }
                if (Block.IsPhysicsType(block)) { run.Error("Cannot reorder physics blocks."); return; }

                block = Block.ToRaw(block);

                if (!run.p.Supports(CpeExt.InventoryOrder)) return;
                run.p.Send(Packet.SetInventoryOrder(block, order, run.p.Session.hasExtBlocks));
            }
            void Clear(ScriptRunner run) {
                if (!run.p.Supports(CpeExt.InventoryOrder)) return;

                //BlockDefinition[] defs = run.p.level.CustomBlockDefs;
                //Unneeded for now, seemingly indexed by server-side ID not raw client

                for (int i = 1; i <= Block.MaxRaw; i++) {
                    run.p.Send(Packet.SetInventoryOrder((ushort)i, 0, run.p.Session.hasExtBlocks));
                }
            }
            void Reset(ScriptRunner run) {
                if (!run.p.Supports(CpeExt.InventoryOrder)) return;
                SendLevelInventoryOrder(run.p);
            }

            //Copy pasted from MCGalaxy due to being internal
            internal unsafe static void SendLevelInventoryOrder(Player pl) {
                BlockDefinition[] defs = pl.level.CustomBlockDefs;
                int maxRaw = pl.Session.MaxRawBlock;
                int count  = maxRaw + 1;

                int* order_to_blocks = stackalloc int[Block.ExtendedCount];
                int* block_to_orders = stackalloc int[Block.ExtendedCount];
                for (int b = 0; b < Block.ExtendedCount; b++) 
                {
                    order_to_blocks[b] = -1;
                    block_to_orders[b] = -1;
                }
            
                // Fill slots with explicit order
                for (int i = 0; i < defs.Length; i++) 
                {
                    BlockDefinition def = defs[i];
                    if (def == null || def.RawID > maxRaw) continue;
                    if (def.InventoryOrder == -1) continue;
                
                    if (def.InventoryOrder != 0) {
                        if (order_to_blocks[def.InventoryOrder] != -1) continue;
                        order_to_blocks[def.InventoryOrder] = def.RawID;
                    }
                    block_to_orders[def.RawID] = def.InventoryOrder;
                }
            
                // Put blocks into their default slot if slot is unused
                for (int i = 0; i < defs.Length; i++) 
                {
                    BlockDefinition def = defs[i];
                    int raw = def != null ? def.RawID : i;
                    if (raw > maxRaw || (def == null && raw >= Block.CPE_COUNT)) continue;
                
                    if (def != null && def.InventoryOrder >= 0) continue;
                    if (order_to_blocks[raw] == -1) {
                        order_to_blocks[raw] = raw;
                        block_to_orders[raw] = raw;
                    }
                }
            
                // Push blocks whose slots conflict with other blocks into free slots at end
                for (int i = defs.Length - 1; i >= 0; i--) 
                {
                    BlockDefinition def = defs[i];
                    int raw = def != null ? def.RawID : i;
                    if (raw > maxRaw || (def == null && raw >= Block.CPE_COUNT)) continue;
                
                    if (block_to_orders[raw] != -1) continue;
                    for (int slot = count - 1; slot >= 1; slot--) {
                        if (order_to_blocks[slot] != -1) continue;
                    
                        block_to_orders[raw]  = slot;
                        order_to_blocks[slot] = raw;
                        break;
                    }
                }
            
                for (int raw = 0; raw < count; raw++) 
                {
                    int order = block_to_orders[raw];
                    if (order == -1) order = 0;
                
                    BlockDefinition def = defs[Block.FromRaw((BlockID)raw)];
                    if (def == null && raw >= Block.CPE_COUNT) continue;
                    // Special case, don't want 255 getting hidden by default
                    if (raw == 255 && def.InventoryOrder == -1) continue;
                
                    pl.Send(Packet.SetInventoryOrder((BlockID)raw, (BlockID)order, pl.Session.hasExtBlocks));
                }
            }
            //End copy paste
        }


    }

    public class Env : IScriptDataComponent {

        string[] colors;
        Weather? weather;
        int?[] props;

        public Env() {
            colors = new string[Enum.GetValues(typeof(EnvColor)).Length];
            weather = null;
            props = new int?[Enum.GetValues(typeof(EnvProp)).Length];
        }
        
        public void UpdatePlayerReference(Player p) { }
        public void Reset() {
            for (int i = 0; i < colors.Length; i++) { colors[i] = null; }
            weather = null;
            for (int i = 0; i < props.Length; i++) { props[i] = null; }
        }

        //Bundled with Env class as env values are relevant if implementing support for older versions of texture change protocol
        public void ChangeTexture(ScriptRunner run) {
            Player p = run.p;
            if (!p.Supports(CpeExt.EnvMapAspect, 2)) {
                p.Message("&WScript tried to send you a texture pack, but your client does not support texture changes.");
                return;
            }
            string url = run.cmdName;

            //Reset to client default so as to not let other textures like mobs, gui, bleed through to new pack(???)
            p.Send(Packet.EnvMapUrlV2("", p.hasCP437));
            if (url == "") {
                p.Send(Packet.EnvMapUrlV2(p.GetTextureUrl(), p.hasCP437));
                return;
            }
            HttpUtil.FilterURL(ref url);
            p.Send(Packet.EnvMapUrlV2(url, p.hasCP437));
        }
        public void ChangeEnv(ScriptRunner run) {
            string message = run.args;
            Player p = run.p;
            if (message.CaselessEq("reset")) {
                p.SendCurrentEnv();
                return;
            }

            if (message.Length == 0) { run.Error("No args provided for env"); return; }
            string[] args = message.SplitSpaces(2);
            if (args.Length < 2) { run.Error("You must provide an argument for type of env property to change as well as value"); return; }
            string prop = run.cmdName;
            string valueString = run.cmdArgs;

            //Handle color
            EnvColor? colorType = GetEnvColorType(prop);
            if (colorType != null) {
                ColorDesc _;
                if (!Colors.TryParseHex(valueString, out _)) {
                    run.Error("env: Could not parse {0} hex color code \"{1}\".", colorType, valueString);
                    return;
                }
                p.Session.SendSetEnvColor((byte)colorType, valueString);
                colors[(byte)colorType] = valueString;
                return;
            }

            //Handle weather
            if (prop.CaselessEq("weather")) {
                Weather? weather = GetEnvWeatherType(valueString);
                if (weather != null) {
                    p.Session.SendSetWeather((byte)weather);
                    this.weather = weather;
                    return;
                }
                run.Error("There is no weather type \"{0}\"", valueString);
                return;
            }


            EnvProp? envPropType = GetEnvMapProperty(prop);
            if (envPropType == null) {
                run.Error("Env property \"{0}\" is not supported.", prop);
                return;
            }

            int? value;
            //Fog special case parses as a boolean
            if (envPropType == EnvProp.ExpFog) {
                bool yesno = false;
                if (CommandParser.GetBool(p, valueString, ref yesno)) {
                    value = yesno ? 1 : 0;
                } else {
                    run.ErrorAbove();
                    return;
                }
            } else {
                int HELPME = 0;
                if (CommandParser.GetInt(p, valueString, "env int value", ref HELPME)) {
                    value = HELPME;
                } else {
                    run.ErrorAbove();
                    return;
                }
            }

            if (envPropType == EnvProp.CloudsSpeed) { value *= 256; }
            p.Send(Packet.EnvMapProperty((EnvProp)envPropType, (int)value));
        }
        enum EnvColor { Sky, Cloud, Fog, Shadow, Sun, Skybox, LavaLight, Lamplight }
        static EnvColor? GetEnvColorType(string type) {
            if (type.CaselessEq("sky"))       { return EnvColor.Sky; }
            if (type.CaselessEq("cloud"))     { return EnvColor.Cloud; }
            if (type.CaselessEq("clouds"))    { return EnvColor.Cloud; }
            if (type.CaselessEq("fog"))       { return EnvColor.Fog; }
            if (type.CaselessEq("shadow"))    { return EnvColor.Shadow; }
            if (type.CaselessEq("sun"))       { return EnvColor.Sun; }
            if (type.CaselessEq("skybox"))    { return EnvColor.Skybox; }
            if (type.CaselessEq("lavalight")) { return EnvColor.LavaLight; }
            if (type.CaselessEq("lamplight")) { return EnvColor.Lamplight; }
            return null;
        }
        public enum Weather { Sun, Rain, Snow }
        static Weather? GetEnvWeatherType(string type) {
            if (type.CaselessEq("sun")) { return Weather.Sun; }
            if (type.CaselessEq("rain")) { return Weather.Rain; }
            if (type.CaselessEq("snow")) { return Weather.Snow; }
            return null;
        }
        static EnvProp? GetEnvMapProperty(string prop) {
            if (prop.CaselessEq("maxfog")) { return EnvProp.MaxFog; }
            if (prop.CaselessEq("expfog")) { return EnvProp.ExpFog; }
            if (prop.CaselessEq("cloudsheight") || prop.CaselessEq("cloudheight")) { return EnvProp.CloudsLevel; }
            if (prop.CaselessEq("cloudspeed")) { return EnvProp.CloudsSpeed; }
            return null;
        }
    }

    public static class ReadOnlyPackages {

        public static Dictionary<string, ReadOnlyPackage> Dic = new Dictionary<string, ReadOnlyPackage>();
        public static void PluginLoad() {
            Dic = new Dictionary<string, ReadOnlyPackage>();
            IEnumerable<Type> readonlyPackages = Wizardry.GetDerivedTypesFor(typeof(ReadOnlyPackage));

            foreach (Type t in readonlyPackages) {
                ReadOnlyPackage readonlyPackage;
                try {
                    readonlyPackage = (ReadOnlyPackage)Activator.CreateInstance(t);
                    readonlyPackage.name = t.Name;
                } catch (MemberAccessException) {
                    //Catch exception when trying to create abstract instances. Do nothing in this case
                    continue;
                }

                Dic[t.Name.ToLower()] = readonlyPackage;
            }
        }

        public static bool GetField(string package, ref string clas, ref string field) {
            int i = package.IndexOf('.');
            if (i < 1 || i == package.Length-1) return false; //must be somewhere in package not start or end

            clas = package.Substring(0, i);
            field = package.Substring(i + 1);
            return true;
        }
        public static ReadOnlyPackage GetReadOnlyPackage(ScriptRunner run, string package) {
            ReadOnlyPackage rop;
            if (!Dic.TryGetValue(package.ToLower(), out rop)) { return null; }
            return rop;
        }

        public abstract class ReadOnlyPackage {
            //Not readonly bc would need to spam constructors in every child class
            public string name;
            /// <summary>
            /// Name of the package as it appears in docs; overload to specify sub fields
            /// </summary>
            public virtual string DocName { get { return name; } }
            public abstract string desc { get; }
            public virtual string[] descLines { get { return new string[] { desc }; } }
            /// <summary>
            /// Always returns a string
            /// </summary>
            public abstract string Getter(ScriptRunner run);
            /// <summary>
            /// Returns null if no field to get
            /// </summary>
            public virtual string Getter(ScriptRunner run, string field) {
                //No error, breaks setsplit on fields like PlayerPos
                //run.Error("Error trying to read preset package \"{0}.{1}\": {2} does not support period-separated fields.",
                //    name, field, name);
                return null;
                //Return null indicates skip this and read the normal package at this package name
            }
            /// <summary>
            /// Should be unused as we don't want to throw errors when reading unknown fields to allow setsplit on fields
            /// </summary>
            public void FieldError(ScriptRunner run, string field, string reason, params string[] args) {
                string prefix = String.Format("Error trying to read preset package \"{0}.{1}\": ", name, field);
                run.Error(prefix+reason, args);
            }
        }

        public class MBCoords : ReadOnlyPackage {
            public override string desc { get { return "The space-separated x y z coordinates of the message block that the script is ran from."; } }
            public override string Getter(ScriptRunner run) {
                return run.cmdData.MBCoords.X + " " + run.cmdData.MBCoords.Y + " " + run.cmdData.MBCoords.Z;
            }
        }
        public class MBX : ReadOnlyPackage {
            public override string desc { get { return "The x y and z coordinates of the message block that the script ran from."; } }
            public override string Getter(ScriptRunner run) {
                return run.cmdData.MBCoords.X.ToString();
            }
        }
        public class MBY : MBX {
            public override string Getter(ScriptRunner run) {
                return run.cmdData.MBCoords.Y.ToString();
            }
        }
        public class MBZ : MBX {
            public override string Getter(ScriptRunner run) {
                return run.cmdData.MBCoords.Z.ToString();
            }
        }


        public class PlayerCoords : ReadOnlyPackage {
            public override string desc { get { return "The space-separated block coordinates of the player."; } }
            public override string Getter(ScriptRunner run) {
                Vec3S32 pos = run.p.Pos.FeetBlockCoords;
                return pos.X + " " + pos.Y + " " + pos.Z;
            }
        }
        public class PlayerHeldBlock : ReadOnlyPackage {
            public override string desc { get { return "The id of the block the player is currently holding."; } }

            public override string Getter(ScriptRunner run) {
                return ScriptActions.SetBlockID.ClientBlockID(run.p.GetHeldBlock()).ToString();
            }
        }
        public class PlayerX : ReadOnlyPackage {
            public override string desc { get { return "The x y and z block coordinates of the player."; } }
            public override string Getter(ScriptRunner run) {
                return run.p.Pos.FeetBlockCoords.X.ToString();
            }
        }
        public class PlayerY : PlayerX {
            public override string Getter(ScriptRunner run) {
                return run.p.Pos.FeetBlockCoords.Y.ToString();
            }
        }
        public class PlayerZ : PlayerX {
            public override string Getter(ScriptRunner run) {
                return run.p.Pos.FeetBlockCoords.Z.ToString();
            }
        }
        public class PlayerCoordsPrecise : ReadOnlyPackage {
            public override string desc { get { return "The space-separated precise block coordinates of the player (32 per-block, for /tp -precise)."; } }
            public override string Getter(ScriptRunner run) {
                return run.p.Pos.X + " " + (run.p.Pos.Y - Entities.CharacterHeight) + " " + run.p.Pos.Z;
            }
        }
        public class PlayerPX : ReadOnlyPackage {
            public override string desc { get { return "The precise x y and z coordinates of the player (32 per-block, for /tp -precise)."; } }
            public override string Getter(ScriptRunner run) {
                return run.p.Pos.X.ToString();
            }
        }
        public class PlayerPY : PlayerPX {
            public override string Getter(ScriptRunner run) {
                return (run.p.Pos.Y - Entities.CharacterHeight).ToString();
            }
        }
        public class PlayerPZ : PlayerPX {
            public override string Getter(ScriptRunner run) {
                return run.p.Pos.Z.ToString();
            }
        }
        public class PlayerCoordsDecimal : ReadOnlyPackage {
            public override string desc { get { return "The space-separated block coordinates of the player (decimal numbers, like used in /tempbot add)."; } }
            public override string Getter(ScriptRunner run) {
                double X = (run.p.Pos.X / 32f) - 0.5f;
                double Y = ((run.p.Pos.Y - Entities.CharacterHeight) / 32f);
                double Z = (run.p.Pos.Z / 32f) - 0.5f;
                return X + " " + Y + " " + Z;
            }
        }
        public class PlayerYaw : ReadOnlyPackage {
            public override string desc { get { return "The player's camera yaw (left and right) in degrees."; } }
            public override string Getter(ScriptRunner run) {
                return Orientation.PackedToDegrees(run.p.Rot.RotY).ToString();
            }
        }
        public class PlayerPitch : ReadOnlyPackage {
            public override string desc { get { return "The player's camera pitch (up and down) in degrees."; } }
            public override string Getter(ScriptRunner run) {
                return Orientation.PackedToDegrees(run.p.Rot.HeadX).ToString();
            }
        }
        public class PlayerPronouns : ReadOnlyPackage {
            public override string desc { get { return "The name of the pronouns the player selected with /pronouns (default, they/them, etc)."; } }
            public override string Getter(ScriptRunner run) {
                return run.p.pronouns.Name;
            }
        }
        public class PlayerClient : ReadOnlyPackage {
            public override string desc { get { return "The player's client name. Empty if no client name is sent (e.g. classic client). SEE ALSO: hasplugin Action"; } }
            public override string Getter(ScriptRunner run) {
                return run.p.Session.appName == null ? "" : run.p.Session.appName;
            }
        }
        public class msgDelay : ReadOnlyPackage {
            public override string desc { get { return "A number used for the delay Action that is automatically scaled based on how many characters the previous msg Action had."; } }
            public override string Getter(ScriptRunner run) {
                double msgDelayMultiplier = 0;
                NumberParser.TryParseDouble(run.GetString("msgDelayMultiplier"), out msgDelayMultiplier);
                return (run.amountOfCharsInLastMessage * msgDelayMultiplier).ToString();
            }
        }
        public class epochMS : ReadOnlyPackage {
            public override string desc { get { return "The number of milliseconds that have passed since 1970-01-01"; } }
            public override string Getter(ScriptRunner run) {
                return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            }
        }
        public class zone : ReadOnlyPackage {
            public override string desc { get { return "The name of the zone the player is currently in. If the player is not in a zone, the string is empty."; } }
            public override string Getter(ScriptRunner run) {
                return run.p.ZoneIn != null ? run.p.ZoneIn.Config.Name : "";
            }
        }
        public class zoneMotd : ReadOnlyPackage {
            public override string desc { get { return "The MOTD of the zone the player is currently in. Similarly to tempblock and tempchunk, this is the original MOTD. If the player is not in a zone, the map MOTD is read."; } }
            public override string Getter(ScriptRunner run) {
                string motd = run.p.ZoneIn != null ? run.p.ZoneIn.Config.MOTD : run.p.level.Config.MOTD;
                return motd != "ignore" ? motd : "";
            }
        }
        public class cef : ReadOnlyPackage {
            public override string desc { get { return "Has a value of \"true\" if the player has cef installed (https://github.com/SpiralP/classicube-cef-loader-plugin)"; } }
            public override string Getter(ScriptRunner run) {
                return run.hasCef ? "true" : "";
            }
        }
        public class webclient : ReadOnlyPackage {
            public override string desc { get { return "Has a value of \"true\" if the player is playing on the web client."; } }
            public override string Getter(ScriptRunner run) {
                return run.hasWebclient ? "true" : "";
            }
        }
        public class mobile : ReadOnlyPackage {
            public override string desc { get { return "Has a value of \"true\" if the player is playing on a mobile device."; } }
            public override string Getter(ScriptRunner run) {
                return run.hasMobile ? "true" : "";
            }
        }

        public class actionCount : ReadOnlyPackage {
            public override string desc { get { return "The integer number of how many actions have ran so far (not counting the action this value is retrieved in)."; } }
            public override string Getter(ScriptRunner run) {
                return run.actionCounter.ToString();
            }
        }
        public class actionLimit : ReadOnlyPackage {
            public override string desc { get { return "The integer number of how many actions this script can run before it automatically terminates."; } }
            public override string Getter(ScriptRunner run) {
                return run.perms.actionLimit.ToString();
            }
        }

        public class LevelName : ReadOnlyPackage {
            public override string desc { get { return "The name of the level the player is in."; } }
            public override string Getter(ScriptRunner run) {
                return run.startingLevel.name;
            }
        }
        public class LevelX : ReadOnlyPackage {
            public override string desc { get { return "The width of the level (along x axis) in blocks."; } }
            public override string Getter(ScriptRunner run) {
                return run.startingLevel.Width.ToString();
            }
        }
        public class LevelY : ReadOnlyPackage {
            public override string desc { get { return "The height of the level (along y axis) in blocks."; } }
            public override string Getter(ScriptRunner run) {
                return run.startingLevel.Height.ToString();
            }
        }
        public class LevelZ : ReadOnlyPackage {
            public override string desc { get { return "The length of the level (along z axis) in blocks."; } }
            public override string Getter(ScriptRunner run) {
                return run.startingLevel.Length.ToString();
            }
        }

        public class PI : ReadOnlyPackage
        {
            public override string desc { get { return "The value of pi."; } }
            public override string Getter(ScriptRunner run){
                return Math.PI.ToString();
            }
        }

        public class Keybind : ReadOnlyPackage {
            public override string DocName { get { return name + ".[key]"; } } 
            public override string desc { get { return null; } }
            public override string[] descLines { get { return new string[] {
                "Returns the name of the [key] the player must press to trigger a hotkey registered via definehotkey.",
                "This is useful to display accurate key names to the player when they have used /keybind to personalize their keys.",
                "For instance, if the player has bound RETURN to NUMPADENTER, keybind.return has the value of \"NUMPADENTER\"",
                "You may find the list of keys here: "+Core.KeyCodeDocsURL,
            }; } }
            public override string Getter(ScriptRunner run) { return null; }
            public override string Getter(ScriptRunner run, string field) {
                string fieldKeyName;
                int fieldKeyCode;
                Hotkeys.GetKeyCode(field, out fieldKeyName, out fieldKeyCode);
                if (fieldKeyName == null) return null;

                int reboundKeyCode = run.scriptData.hotkeys.keybinds.Filter(fieldKeyCode);
                return Hotkeys.GetKeyName(reboundKeyCode);
            }
        }
    }

    public class WebPage {

        const string TAB_NAME = "λTAB_NAME";
        const string MARKDOWN_CONTENTS = "λMARKDOWN_CONTENTS";

        static string[] template = new string[] {
            "<!DOCTYPE html>",
            "<html lang=\"en\">",
            "  <head>",
            "    <meta charset=\"UTF-8\" />",
            "    <meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\" />",
            "    <title>"+TAB_NAME+"</title>",
            "    <style>",
            "      body {{",
            "        font-family: Tahoma, Verdana, Arial, sans-serif;",
            "        color: #cccccc;",
            "        background-color: #1f1f1f;",
            "      }}",
            "      a {{",
            "        color: #3391ff;",
            "      }}",
            "    </style>",
            "",
            "    <script type=\"module\" src=\"https://spiralp.github.io/notawesome-website-renderer/index.js\"></script>",
            "  </head>",
            "  <body>",
            "    <pre>",
            "       "+MARKDOWN_CONTENTS+"",
            "    </pre>",
            "  </body>",
            "</html>",
        };

        public readonly List<string> contents = new List<string>();
        public WebPage(string tabName, List<string> markdown) {
            foreach (string line in template) {
                if (line.IndexOf('λ') != -1) {
                    if (line.Contains(TAB_NAME)) {
                        contents.Add(line.Replace(TAB_NAME, tabName));
                        continue;
                    }
                    if (line.Contains(MARKDOWN_CONTENTS)) {
                        foreach (string mline in markdown) {
                            //Need to escape < > I guess
                            contents.Add(EscapeHTML(mline));
                        }
                        continue;
                    }
                }
                contents.Add(line);
            }
        }

        static string EscapeHTML(string text) {
            return text
              .Replace("&", "&amp;")
              .Replace("<", "&lt;")
              .Replace(">", "&gt;")
              .Replace("\"", "&quot;")
              .Replace("'", "&#39;");
        }
    }
    public static class Docs {
        public static void PluginLoad() {
            if (!Core.IsNA2) { return; }

            IEnumerable<Type> types = Wizardry.GetDerivedTypesFor(typeof(Section));
            List<Section> sections = new List<Section>();

            foreach (Type t in types) {
                Section section;
                //Log.Msg("{0} becomes {1}", t.Name, t.Name.Substring("Action".Length).ToLowerInvariant());
                try {
                    section = (Section)Activator.CreateInstance(t);
                } catch (MemberAccessException) {
                    //Catch exception when trying to create abstract instances. Do nothing in this case
                    continue;
                }
                sections.Add(section);
            }


            List<string> docs = new List<string>();
            docs.Add("-```nas");
            docs.Add("Welcome to the documentation for /script and /oss.");
            docs.Add(DateLine());
            docs.Add("");
            docs.Add("Below you will find the following sections:");
            docs.AddRange(DescribeSections(sections));
            foreach (Section section in sections) { docs.AddRange(section.Lines()); }
            docs.Add("-```");

            Commentify(docs);

            Write(new WebPage("nas documentation", docs).contents);
        }
        static string DateLine() {
            DateTime date = DateTime.UtcNow;
            string dateFormatted = date.ToString("yyyy-MM-dd");
            return "This file was generated from script source code on " + dateFormatted;
        }
        static List<string> DescribeSections(List<Section> sections) {
            List<string> lines = new List<string>();
            foreach (Section s in sections) {
                lines.Add("    " + s.Name + " section");
            }
            lines.Add("");
            lines.Add("");
            return lines;
        }
        static void Write(List<string> lines) {
            string folder = Core.NA2WebFileDirectory + "docs/nas/language/";
            if (!Directory.Exists(folder)) {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllLines(folder + "documentation.html", lines);
        }
        /// <summary>
        /// Places a comment before every line not beginning with -
        /// </summary>
        static void Commentify(List<string> lines) {
            for (int i = 0; i < lines.Count; i++) {
                if (lines[i].Length == 0) { continue; }
                if (lines[i][0] == '-') {
                    lines[i] = lines[i].Substring(1);
                    lines[i] = "   " + lines[i];
                    continue;
                }
                lines[i] = "// " + lines[i];
            }
        }

        public abstract class Section {
            const string BARRIER = "|-------------------------------------------------------------------------------------------------------------------------------------------|";
            public abstract string Name { get; }
            public abstract List<string> Body();
            public List<string> Lines() {
                List<string> lines = new List<string>();
                lines.Add(BARRIER);
                lines.Add(BARRIER);
                lines.Add("    Welcome to the " + Name + " section.");
                lines.Add(BARRIER);
                lines.Add(BARRIER);
                lines.Add("");
                lines.Add("");
                lines.AddRange(Body());
                lines.Add("");
                lines.Add("");
                lines.Add("");
                return lines;
            }
        }
        public class ActionSection : Section {
            public override string Name { get { return "Action"; } }

            public override List<string> Body() {
                List<string> body = new List<string>();


                foreach (var pair in ScriptActions.Dic) {

                    //add the action name to the start of the documentation
                    string[] doc = (string[])pair.Value.documentation.Clone();
                    doc[0] = pair.Value.name + " " + doc[0];

                    body.AddRange(doc);
                    body.Add("");
                }
                return body;
            }
        }
        public class IfSection : Section {
            public override string Name { get { return "If Statement"; } }

            static string[] body = new string[] {
                "if [package] [Action]",
                "    The [Action] will only be performed if [package] has a value of \"true\".",
                "",
                "if [package]|=|[package to compare to] [Action]",
                "    The [Action] will only be performed if [package] has the same value as [package to compare to].",
                "    Note the usage of the pipe symbol | to separate the arguments.",
                "    This comparison is not case sensitive.",
                "    For example:",
                "-       set password fittelsnof",
                "-       if runArg2|=|password msg Drow: Okay, you can enter.",
                "    You can surround [package to compare to] with quotes to compare to a literal value instead of a package.",
                "    However, be aware that spaces cannot be used.",
                "    For example:",
                "-       if runArg1|=|\"keypad\" msg You check the keypad...",
                "    The advantage of using a literal is you don't have to setup a package to compare to.",
                "",
                "if [package]|[operator]|[number or package] [Action]",
                "    The [Action] will only be performed if the statement is true.",
                "    Valid operators are =, >, >=, <, <=",
                "    For example:",
                "-       if myGemCount|<|bowGemPrice msg Sorry, you don't have enough gems to afford this bow.",
                "-       if myGemCount|>=|2 msg Prospector: Well I'll be; you did manage to find more than one...!",
                "",
                "if [package]|has|[package to test for] [Action]",
                "   The [Action] will only be performed if [package] contains the value of [package to test for].",
                "   For example:",
                "       set myDialogue You: Wow I didn't notice you there",
                "       if myDialgue|has|\"wow\" msg Ninja: I did not mean to startle you.",
                "",
                "if item [ITEM_NAME] [Action]",
                "    The [Action] will only be performed if the player has the given item.",
                "",
                "if label [#label] [Action]",
                "    The [Action] will only be performed if the [#label] exists in the script.",
                "    For convenience's sake, runArgs passed along with [#label] are ignored when checking.",
                "",
                "For any of the above, \"if\" can be substituted for \"ifnot\" to reverse the logic.",
                "    For example:",
                "-       ifnot recognized msg Shady dude: I don't know you.",
                "",
                "else [Action]",
                "    The [Action] will only be performed if the previous conditional statement failed.",
                "    For example:",
                "-       ifnot recognized msg Shady dude: I don't know you.",
                "-       else msg Shady dude: Wait a minute... I think I might recognize you.",
            };

            public override List<string> Body() {
                return body.ToList();
            }
        }
        public class ReadOnlySection : Section {
            public override string Name { get { return "Preset packages"; } }

            static string[] runArgDocs = new string[] {
                "runArg[number]",
                "   The arguments that are passed along with the #label when the script is run.",
                "   The 0th runArg is always the name of the label the script started from.",
                "   The following runArgs are optional and will be given the value of the extra arguments you pass along with a label.",
                "   For example: /oss #entryDenied|The_Club|you're_not_cool.",
                "-      #entryDenied",
                "-          msg You can't enter {runArg1} because {runArg2}",
                "-          kill",
                "-          // result: The player is murdered and recieves the message \"You can't enter The Club because you're not cool.\"",
                "-      quit",
                "   This is extremely useful if you want to have reuseable macros that perform some set of actions many times but with only slightly different details",
                "   (like a name or number difference).",
                "   If you use a runArg that has not been specified, it will have no value or count as 0 if used as a number.",
                "   For example, running the above script but with just \"/oss #entryDenied\" would result in \"You can't enter  because  \"",
                "   As a final note, you can change runArgs when you specify labels with goto, jump, call, newthread, and reply actions.",
                "   For example:",
                "-      #clubEntrance",
                "-          msg You approach the bouncer...",
                "-          delay 2000",
                "-          ifnot item SUNGLASSES jump #entryDenied|The_Club|you're_not_cool.",
                "-          ",
                "-          msg You're always welcome here, cool cat.",
                "-      quit",
            };

            public override List<string> Body() {
                List<string> body = new List<string>();


                //Can't index a dictionary normally... work around by converting to list first
                List<KeyValuePair<string, ReadOnlyPackages.ReadOnlyPackage>> pairs = new List<KeyValuePair<string, ReadOnlyPackages.ReadOnlyPackage>>(); //OUGH
                foreach (KeyValuePair<string, ReadOnlyPackages.ReadOnlyPackage> pair in ReadOnlyPackages.Dic) {
                    pairs.Add(pair);
                }

                for (int i = 0; i < pairs.Count; i++) {
                    KeyValuePair<string, ReadOnlyPackages.ReadOnlyPackage> pair = pairs[i];
                    string[] nextDesc = (i < pairs.Count-1) ? pairs[i + 1].Value.descLines : null;

                    body.Add(pair.Value.DocName);
                    if (nextDesc == null || !DescsSame(pair.Value.descLines, nextDesc)) {
                        foreach (string line in pair.Value.descLines) {
                            body.Add("    " + line);
                        }
                        body.Add("");
                    }
                }
                body.AddRange(runArgDocs);
                return body;
            }
            static bool DescsSame(string[] a, string[] b) {
                if (a.Length != b.Length) return false;
                for (int i = 0; i < a.Length; i++) {
                    if (a[i] != b[i]) return false;
                }
                return true;
            }
        }
        public class LabelSection : Section {
            public override string Name { get { return "Special Labels"; } }

            static string[] body = new string[] {
                "#input",
                "    If it exists, this label will be called every time the player does the command /input.",
                "    The arguments the player give to /input will be passed to the packages runArg1 and runArg2. runArg1 is always the very first word, and runArg2 contains all of the rest of the words.",
                "    For example, \"/input password king of kings\" will result in:",
                "    runArg1 = password",
                "    runArg2 = king of kings",
                "    This label is also called by hotkeys defined with the definehotkey Action.",
                "    As a side note, as usual with runArgs, underscores cannot be used because they are automatically converted to spaces.",
                "",
                "#accessControl",
                "    This only works for staff scripts.",
                "    Before the player joins a map, the server checks if a script matching the map name exists.",
                "    If that script exists and has the label #accessControl, that label will be ran.",
                "    If the package \"denyAccess\" is set to \"true\" when the script quits, then the player will be denied access to the map.",
                "    It's important to note that this runs /before/ player joins the map, so it cannot act as a spawn MB that initializes temporary packages or whatnot, since joining a map resets packages.",
                "",
                "#onJoin",
                "    Once the player joins a map this label will be run automatically.",
                "",
                "#onExit",
                "    This only works for staff scripts.",
                "    When the player leaves a map, this label will be run automatically.",
                "    It will run while the player is in the new map, after packages are reset.",
                "    It will also run if the player disconnects from the server while on a map utilising it.",
            };

            public override List<string> Body() {
                return body.ToList();
            }
        }
        public class ClickSection : Section {
            public override string Name { get { return "ClickEvent packages"; } }

            static string[] body = new string[] {
                "When a script is ran from clickevent,",
                "there is a special group of packages that give you information about the click.",
                "    click.button",
                "        This can have the value of Left, Right, or Middle",
                "    click.coords",
                "        This is the block coordinates the player clicked. Any out-of-map coordinate means no block was targeted.",
                "    click.coordsX",
                "    click.coordsY",
                "    click.coordsZ",
                "        click.coords accessible via a given axis",
                "    click.yaw",
                "    click.pitch",
                "        The yaw and pitch of the player when they clicked. This is more precise than typical PlayerYaw and PlayerPitch",
                "    click.face",
                "        The side of the block the player clicked. This can have the value of:",
                "        None, AwayX, TowardsX, AwayY, TowardsY, AwayZ, or TowardsZ",
            };

            public override List<string> Body() {
                return body.ToList();
            }
        }
        public class ClientActionSection : Section {
            public override string Name { get { return "ClientActionEvent packages"; } }

            static string[] body = new string[] {
                "When a script is ran from clientactionevent,",
                "there is a special group of packages that give you information about the action.",
                "    clientaction.type has the following possible values:",
                "        InventorySelected",
                "        InventoryToggled",
                "        LevelSaved",
                "        Respawned",
                "        SpawnUpdated",
                "        TexturePackChanged",
                "        TexturePackPromptResponse",
                "        ThirdPersonChanged",
                "        HotbarIndexChanged",
                "    clientaction.value will depend on the clientaction.type",
                "        BlockListSelected - the ID of the block the player selected from the block menu.",
                "        BlockListToggled - \"True\" if the block list was opened, \"False\" if it was closed.",
                "        LevelSaved - no value.",
                "        Respawned - no value. Coordinates are retrieved by other names, specified below.",
                "        SpawnUpdated - no value. Coordinates are retrieved by other names, specified below.",
                "        TexturePackChanged - \"Failure\", \"FromServer\", \"FromUser\"",
                "        TexturePackPromptResponse - \"Opened\", \"Accepted\", or \"Denied\"",
                "        ThirdPersonChanged - \"FirstPerson\", \"ThirdPerson\", or \"FrontFacingThirdPerson\"",
                "        HotbarIndexChanged - a pair of numbers separated by a space: the hotbar number (player may switch between multiple hotbars) and the hotbar's current slot.",
                "    clientaction.coords",
                "        When applicable, contains the block coordinates of the action.",
                "    clientaction.x",
                "    clientaction.y",
                "    clientaction.z",
                "        Same as above, but split into individual axes.",
                "    clientaction.coordsprecise",
                "        When applicable, contains the precise coordinates of the action (integer 32-per block, like for /tpp).",
                "    clientaction.pX",
                "    clientaction.pY",
                "    clientaction.pZ",
                "        Same as above, but split into individual axes.",
                "    clientaction.coordsdecimal",
                "        When applicable, contains the block coordinates of the action (decimal values, like for /tempbot add).",
                "    clientaction.dX",
                "    clientaction.dY",
                "    clientaction.dZ",
                "        Same as above, but split into individual axes.",
            };

            public override List<string> Body() {
                return body.ToList();
            }
        }
        public class NotesSection : Section {
            public override string Name { get { return "Important Notes"; } }

            static string[] body = new string[] {
                "All Action names are case sensitive.",
                "All labels are case sensitive.",
                "All packages are NOT case sensitive, even if they appear to use very consistent case rules in the examples and documentation.",
                "",
                "You can unwrap packages into any text of the script except for the names of Actions, \"if\", \"ifnot\", and \"#labels\" that begin a line.",
                "    THIS IS INCREDIBLY POWERFUL:",
                "    You can dynamically change what the script is going to do by using the values of packages to modify Action arguments or names of other packages.",
                "    (programming folks: can you figure out how to do arrays?)",
            };

            public override List<string> Body() {
                return body.ToList();
            }
        }
        public class TopLevelStatementsSection : Section {
            public override string Name { get { return "Top Level Statements"; } }
            public override List<string> Body() {
                return Script.Uses.Documentation.ToList();
            }
        }
        public class StaffSection : Section {
            public override string Name { get { return "Staff (non OS)"; } }

            static string[] body = new string[] {
                "For a package to be \"saved\", its name should end with a period. For example, imagine we wanted to save how many eggs were collected in egg2022.",
                "We could do:",
                "-   set eggCount. 20",
                "And this package would persist even if you left the map or logged out.",
                "We can access this package in other scripts by prefixing the package with \"@scriptname_\". For example:",
                "-   show @egg2022_eggCount.",
                "IMPORTANT: The period is *part of the package name* as well as marking that it is permanently saved.",
                "For example, if you are using eggCount. to save the eggs, \"eggCount\" (no period) will not give you the correct egg count,",
                "because it is a different package once the period is removed.",
            };

            public override List<string> Body() {
                return body.ToList();
            }
        }
    }

    public static class Wizardry {
        public static IEnumerable<Type> GetDerivedTypesFor(Type baseType) {
            var assembly = System.Reflection.Assembly.GetExecutingAssembly();

            return assembly.GetTypes()
                .Where(baseType.IsAssignableFrom)
                .Where(t => baseType != t);
        }
    }


    public class ReplyData {
        public readonly string scriptName;
        public readonly string labelName;
        public readonly List<string> runArgs;
        public readonly RunnerPerms perms;
        public readonly bool notifyPlayer;
        public ReplyData(string scriptName, string labelName, List<string> runArgs, RunnerPerms perms, bool notifyPlayer) {
            this.scriptName = scriptName;
            this.labelName = labelName;
            this.runArgs = runArgs;
            this.perms = perms;
            this.notifyPlayer = notifyPlayer;
        }
    }


    /// <summary>
    /// ScriptEvent
    /// </summary>
    public class Sevent {
        [Flags]
        public enum ThreadingType : int {
            Sync  = 1 <<  0,
            Async = 1 <<  1,
            Both  = Sync | Async
        }

        /// <summary>
        /// The level this event was registered in
        /// </summary>
        public readonly Level level;
        public readonly RunnerPerms perms;
        /// <summary>
        /// What you would pass to Script.Get e.g. os/goodlyay+24 or shrine
        /// </summary>
        public readonly string scriptName;
        public readonly string scriptLabel;
        public readonly ThreadingType threadingType;
        public readonly object arg;

        public Sevent(Level level, RunnerPerms perms, string scriptName, string scriptLabel, ThreadingType threadingType, object arg = null) {
            this.level = level;
            this.perms = perms;
            this.scriptName = scriptName;
            this.scriptLabel = scriptLabel;
            if (threadingType == ThreadingType.Both) {
                throw new ArgumentException("Any given Sevent may only be one threading type (passed type \"" + threadingType + "\")");
            }
            this.threadingType = threadingType;
            this.arg = arg;
        }

        public CommandData GetCommandData(Vec3S32 coords) {
            CommandData data = default(CommandData);
            data.Context = CommandContext.MessageBlock;
            data.Rank = perms.staffPermission ? LevelPermission.Nobody : LevelPermission.Guest;
            data.MBCoords = coords;
            return data;
        }
    }
    public class SevGroup : IScriptDataComponent {
        public Sevent async;
        public Sevent sync;
        public SevGroup() { }

        public bool active { get { return async != null || sync != null; } }
        public void Register(Sevent sevent, Sevent.ThreadingType threadingType) {
            if (threadingType == Sevent.ThreadingType.Async) { async = sevent; } else { sync = sevent; }
        }

        public void Unregister(Sevent.ThreadingType threadingType) {
            if (threadingType == Sevent.ThreadingType.Async) { async = null; } else { sync = null; }
        }
        public void Reset() {
            async = null;
            sync = null;
            data = null;
        }
        public void UpdatePlayerReference(Player p) { }

        public object data = null;
    }

    /// <summary>
    /// Context passed to the script runner about how it was triggered (e.g. via clickevent or clientactionevent)
    /// </summary>
    public abstract class TriggerContext {
        protected abstract string FieldPrefix { get; }
        /// <summary>
        /// Returns null if the stringName is not affiliated with this context
        /// </summary>
        public string GetValue(ScriptRunner run, string stringName) {
            string prefix = FieldPrefix;
            if (!(stringName.CaselessStarts(prefix) && stringName.Length > prefix.Length)) { return null; }

            string field = stringName.Substring(prefix.Length);
            string value = GetField(field.ToLower());
            if (value == null) { run.Error("There is no {0} field \"{1}\"", prefix.Substring(0, prefix.Length-1), field); return null; }
            return value;
        }
        protected abstract string GetField(string field);
    }
    public class ClientActionContext : TriggerContext {
        protected override string FieldPrefix { get { return "clientaction."; } }

        readonly NotifyAction action;
        public ClientActionContext(NotifyAction action) {
            this.action = action;
        }
        protected override string GetField(string field) {
            if (field == "type") { return action.type.ToString(); }



            if (action.value is Position) {
                if (field == "value") {
                    return "";
                }
                Position pos = (Position)action.value;

                Vec3S32 blockCoords = pos.FeetBlockCoords;
                if (field == "coords") { return String.Format("{0} {1} {2}", blockCoords.X, blockCoords.Y, blockCoords.Z); }
                if (field == "x") { return blockCoords.X.ToString(); }
                if (field == "y") { return blockCoords.Y.ToString(); }
                if (field == "z") { return blockCoords.Z.ToString(); }

                int posY = pos.Y - Entities.CharacterHeight;
                if (field == "coordsprecise") { return pos.X + " " + posY + " " + pos.Z; }
                if (field == "px") { return pos.X.ToString(); }
                if (field == "py") { return  posY.ToString(); }
                if (field == "pz") { return pos.Z.ToString(); }

                Vec3F32 blockCoordsDecimal = new Vec3F32(pos.X / 32f, posY / 32f, pos.Z / 32f);
                if (field == "coordsdecimal") { return blockCoordsDecimal.X + " " + blockCoordsDecimal.Y + " " + blockCoordsDecimal.Z; }
                if (field == "dx") { return blockCoords.X.ToString(); }
                if (field == "dy") { return blockCoords.Y.ToString(); }
                if (field == "dz") { return blockCoords.Z.ToString(); }
                return null;
            }

            if (field == "value") {
                if (action is NotifyActionInventorySelected) {
                    NotifyActionInventorySelected sel = (NotifyActionInventorySelected)action;
                    return Block.ToRaw(sel.selectedBlock).ToString();
                }
                return action.valueString;
            }

            return null;
        }
    }
    public class ClickContext : TriggerContext {
        protected override string FieldPrefix { get { return "click."; } }

        public readonly MouseButton button;
        public readonly MouseAction action;
        public readonly ushort x, y, z, yaw, pitch;
        public readonly byte entity;
        public readonly TargetBlockFace face;

        public ClickContext(
        MouseButton button, MouseAction action,
        ushort yaw, ushort pitch,
        byte entity, ushort x, ushort y, ushort z,
        TargetBlockFace face) {
            this.button = button; this.action = action;
            this.x = x; this.y = y; this.z = z;
            this.yaw = yaw; this.pitch = pitch;
            this.entity = entity;
            this.face = face;
        }

        double PackedToDeg(ushort rot) {
            double rotRad = rot * packed2Rad;
            return rotRad * rad2Deg;
        }
        const double packed2Rad = (2 * Math.PI) / 65536.0;
        const double rad2Deg = 180 / Math.PI;

        protected override string GetField(string field) {
            if (field == "button") { return button.ToString(); }
            //if (field == "action") { return action.ToString(); } //Useless as action is always same
            if (field == "coords") { return x + " " + y + " " + z; }
            if (field == "coordsx") { return x.ToString(); }
            if (field == "coordsy") { return y.ToString(); }
            if (field == "coordsz") { return z.ToString(); }
            if (field == "yaw") { return PackedToDeg(yaw).ToString(); }
            if (field == "pitch") { return PackedToDeg(pitch).ToString(); }
            if (field == "face") { return face.ToString(); }
            return null;
        }
    }


    /// <summary>
    /// Distinct from ScriptData for the purposes of loading data of an offline player.
    /// </summary>
    public class SavedScriptData {
        public const string savePath = "text/inventory/";
        public const string prefixedMarker = "@";

        public Dictionary<string, string> GetPackages() {
            //This class may be initialised outside of ScriptData, in which case it will not have an assigned packagesLocker object
            if (packagesLocker == null) packagesLocker = new object();
            return ScriptData._GetPackages(values, packagesLocker);
        }

        internal readonly Dictionary<string, string> values = new Dictionary<string, string>();
        public readonly string playerName;
        object packagesLocker;
        private SavedScriptData() { }
        internal SavedScriptData(string playerName, object packagesLocker = null) {
            this.playerName = playerName;
            this.packagesLocker = packagesLocker;
            string _, fileName;
            if (!DoesDirectoryExist(out _, out fileName) || !File.Exists(fileName)) { return; } //no data to load

            string value = "";
            using (StreamReader sr = new StreamReader(fileName)) {
                while ((value = sr.ReadLine()) != null) {
                    if (!value.StartsWith(prefixedMarker)) { continue; } //something went terribly wrong there should not be data that doesn't begin with a fully formed saved string name
                    string[] bits = value.SplitSpaces(2);
                    if (bits.Length < 2) { continue; }
                    values[bits[0]] = bits[1];
                }
            }
        }
        /// <summary>
        /// Offline data retrieval. For online, use ScriptData.GetString
        /// </summary>
        internal string GetString(string stringName, RunnerPerms perms, string scriptName) {
            bool saved; //C# from the 1980s doesn't support discards
            stringName = ScriptData.ValidateStringName(stringName, perms, scriptName, out saved); //OK to throw as calling plugin must deal with this
            if (!saved) return "";

            string value;
            if (!values.TryGetValue(stringName, out value)) return "";
            return value;
        }
        /// <summary>
        /// Offline data entry. For online, use ScriptData.SetString
        /// </summary>
        internal void SetString(string stringName, string value, RunnerPerms perms, string scriptName) {
            bool saved;
            stringName = ScriptData.ValidateStringName(stringName, perms, scriptName, out saved); //OK to throw as calling plugin must deal with this
            if (!saved) return;

            values[stringName] = value;
            WriteSavedStringsToDisk();
        }

        bool DoesDirectoryExist(out string filePath, out string fileName) {
            //delete wrong location of data.txt xDDDD
            if (File.Exists(savePath + playerName + "/data.txt")) {
                File.Delete(savePath + playerName + "/data.txt");
                //p.Message("Script debug text: deleted wrong data.txt &[This message means it is working as intended and you will only see it once.");
            }

            filePath = savePath + playerName + "/data/";
            fileName = filePath + "data.txt";
            return Directory.Exists(filePath);
        }
        internal void WriteSavedStringsToDisk() {
            //if (savedStrings.Count == 0) { return; } //if all saved data is erased the file still needs to be written to to reset it so this should stay commented out

            string filePath, fileName;
            if (!DoesDirectoryExist(out filePath, out fileName)) { Directory.CreateDirectory(filePath); }

            using (StreamWriter file = new StreamWriter(fileName, false)) {
                foreach (KeyValuePair<string, string> entry in values) {
                    if (entry.Value.Length == 0) { continue; }
                    file.WriteLine(entry.Key + " " + entry.Value);
                    //p.Message("&ewriting &0{0}&e to {1}", entry.Key+" "+entry.Value, fileName);
                }
            }
        }
    }

    public interface IScriptDataComponent {
        /// <summary>
        /// IScriptDataComponent
        /// </summary>
        public void UpdatePlayerReference(Player p);
        /// <summary>
        /// IScriptDataComponent
        /// </summary>
        public void Reset();
    }
    public class ScriptData {

        public static Dictionary<string, string> _GetPackages(Dictionary<string, string> values, object packagesLocker) {
            lock (packagesLocker) {
                Dictionary<string, string> all = new Dictionary<string, string>();
                foreach (var pair in values) {
                    all[pair.Key] = pair.Value;
                }
                return all;
            }
        }
        public Dictionary<string, string> GetPackages() {
            return _GetPackages(strings, packagesLocker);
        }

        public const string savedMarker = ".";
        public const string extrasKey = "ccsPlugin_ScriptData";
        
        public Player p;
        List<IScriptDataComponent> components = new List<IScriptDataComponent>();
        public bool frozen = false;
        public string customMOTD = null;
        public Vec3S32? stareCoords = null;
        public ReplyData[] replies = new ReplyData[CmdReplyTwo.maxReplyCount];

        public SevGroup clickEvents;
        public SevGroup chatEvents;
        public SevGroup zoneChangedEvents;
        public SevGroup coordChangedEvents;

        public readonly object clientActionLocker = new object();
        public SevGroup clientActionEvents;


        public string prevModel = null;
        //If this isn't null, it means changeskin action was used
        public string prevSkin = null;

        private readonly object packagesLocker = new object();
        private readonly Dictionary<string, string> strings = new Dictionary<string, string>();
        public readonly SavedScriptData savedData;
        private readonly Dictionary<string, bool> osItems = new Dictionary<string, bool>();

        private readonly object activeScriptsLocker = new object();
        public void AddActiveScript(ScriptRunner runner) {
            lock (activeScriptsLocker) {
                activeScripts.Add(runner);
            }
        }
        public void RemoveActiveScript(ScriptRunner runner) {
            lock (activeScriptsLocker) {
                activeScripts.Remove(runner);
            }
        }
        private List<ScriptRunner> activeScripts = new List<ScriptRunner>();

        public bool debugging = false;
        public int debuggingDelay = 0;

        public void ShowAllStrings() {
            if (strings.Count == 0) { p.Message("There are no packages to show"); return; }

            lock (packagesLocker) {
                var all = new List<KeyValuePair<string, string>>();
                foreach (var pair in strings) {
                    all.Add(new KeyValuePair<string, string>(pair.Key, pair.Value));
                }
                //alphabetical sort
                all.Sort((name1, name2) => string.Compare(name1.Key, name2.Key));

                foreach (var pair in all) {
                    ScriptActions.Show.DisplayValue(p, pair.Key.ToLower(), pair.Value);
                }
            }
        }


        public Hotkeys hotkeys;
        public PersistentAnnouncements persistentAnnouncements;
        public Env env;

        private void SetRepliesNull() {
            for (int i = 0; i < replies.Length; i++) {
                replies[i] = null;
            }
        }
        public void ResetReplies() {
            for (int i = 0; i < CmdReplyTwo.maxReplyCount; i++) {
                if (replies[i] == null) { continue; } //dont erase CPE lines that don't have a reply to clear
                p.SendCpeMessage(CmdReplyTwo.GetReplyMessageType(i + 1), "", CmdReplyTwo.replyPriority); //the message type is 1-6 and we iterate 0-5, hence +1
            }
            SetRepliesNull();
        }
        //prevent empty constructor from being used
        private ScriptData() { }
        public ScriptData(Player p) {
            this.p = p;
            SetRepliesNull();

            components.Add(clickEvents        = new SevGroup());
            components.Add(chatEvents         = new SevGroup());
            components.Add(zoneChangedEvents  = new SevGroup());
            components.Add(coordChangedEvents = new SevGroup());
            components.Add(clientActionEvents = new SevGroup());

            components.Add(hotkeys = new Hotkeys(p));
            components.Add(persistentAnnouncements = new PersistentAnnouncements(p));
            components.Add(env = new Env());

            savedData = new SavedScriptData(p.name, packagesLocker);
        }
        public void Save() {
            savedData.WriteSavedStringsToDisk();
            hotkeys.keybinds.SaveBinds();
        }
        public void UpdatePlayerReference(Player p) {
            this.p = p;
            foreach (IScriptDataComponent comp in components) {
                comp.UpdatePlayerReference(p);
            }
        }
        public void OnPlayerSpawning() {

            CancelScripts(false);

            if (debugging) p.Message("Script debugging mode is now &cfalse&S.");
            debugging = false;
            debuggingDelay = 0;

            foreach (IScriptDataComponent comp in components) {
                comp.Reset();
            }

            ResetReplies();
            frozen = false;
            stareCoords = null;
            Reset(true, true, "");


            prevModel = null;
            //No RevertSkin here since it's already done right before joining a level
            customMOTD = null;
        }
        public List<string> CancelScripts(bool getList) {

            List<string> totalCancelled = getList ? new List<string>() : null;

            lock (activeScriptsLocker) {
                for (int i = activeScripts.Count - 1; i >= 0; i--) {
                    lock (activeScripts[i].delayThread) {
                        activeScripts[i].cancelled = true;
                        Monitor.Pulse(activeScripts[i].delayThread); // Stops ongoing delay
                        if (getList) totalCancelled.Add(activeScripts[i].script.name + " " + activeScripts[i].originalStartLabel);
                        activeScripts.Remove(activeScripts[i]);
                    }
                }
            }
            return totalCancelled;
        }
        public void RevertSkin(bool respawnEntity) {
            if (prevSkin == null) return;

            if (respawnEntity) {
                ScriptActions.ChangeSkin.SetSkin(p, prevSkin);
            } else {
                p.SkinName = prevSkin;
            }
            prevSkin = null;
        }
        public void Reset(bool packages, bool items, string matcher) {
            if (packages) { ResetDict(strings, matcher); }
            if (items) { ResetDict(osItems, matcher); }
        }
        void ResetDict<T>(Dictionary<string, T> dict, string matcher) {
            lock (packagesLocker) {
                dict.Clear(matcher);
            }
        }
        /// <summary>
        /// Only resets strings that belong to this script (qualified prefix is automatically added)
        /// </summary>
        public void ResetSavedStrings(string scriptName, string matcher) {
            if (matcher.StartsWith(SavedScriptData.prefixedMarker)) {
                throw new ArgumentException(String.Format(
                    "Resetdata may not target saved packages belonging to any other script. Do not qualify your matcher by prefixing {0}.",
                    SavedScriptData.prefixedMarker));
            }

            string prefix = (SavedScriptData.prefixedMarker + scriptName + "_").ToUpper();
            string pattern = prefix + "*" + matcher;
            if (!(matcher.Contains("*") || matcher.Contains("?"))) {
                //if there are no special characters, it's a generic "contains" search, so add asterisk at the end
                pattern = pattern + "*";
            }
            ResetDict(savedData.values, pattern);
        }

        /// <summary>
        /// Throws InvalidOperationException if varName is a saved package and it is incompatible with the RunnerPerms save.
        /// Without save permissions, strings are never saved.
        /// With save permissions, strings are saved if they end with a period. Saved strings are always prefixed with the @scriptname_
        /// if they aren't prefixed with the script name, it is automatically added
        /// e.g. @egg2021_eggCount.
        /// </summary>
        public static string ValidateStringName(string varName, RunnerPerms perms, string scriptName, out bool saved) {
            saved = false;
            varName = varName.ToUpper();
            scriptName = scriptName.ToUpper();
            if (!perms.canSaveAny) { return varName; }
            if (!varName.EndsWith(savedMarker)) {
                if (varName.StartsWith(SavedScriptData.prefixedMarker)) {
                    throw new InvalidOperationException(String.Format(
                            "Package &b{0}&S begins with {1} to target other script's saved packages, but does not end with the '.' saved marker.",
                            varName.ToLower(), SavedScriptData.prefixedMarker));
                }
                return varName;
            }

            saved = true;

            //Scripter has manually prefixed the marker to target a given script
            if (varName.StartsWith(SavedScriptData.prefixedMarker)) {

                //Script can edit its own data, but may not edit others. Throw as this is likely a mistake.
                if (perms.save == RunnerPerms.Save.ScriptOnly) {
                    throw new InvalidOperationException(String.Format(
                            "The \"{0}\" prefix used to target saved packages of other scripts is not allowed when this script ({1}) may only edit its own saved packages.",
                            SavedScriptData.prefixedMarker, scriptName.ToLower()+Script.EXT));
                }

                if (perms.save == RunnerPerms.Save.OsScriptGroup) {
                    //SCRIPTNAME:
                    // os/girl+
                    // os/girl+arbitrary
                    int scriptPlus = scriptName.IndexOf('+');
                    if (scriptPlus == -1) {
                        throw new InvalidOperationException(String.Format(
                                "Script &b{0}&S has save permission of {1}, but its name has no +. Therefore, an os script group for it cannot be determined.",
                                scriptName.ToLower()+Script.EXT, perms.save));
                    }
                    //VARNAME:
                    // @os/girl+_arbitrary.
                    // @os/girl+arbitrary_arbitrary.
                    int varPlus = varName.IndexOf('+');
                    if (varPlus == -1) {
                        throw new InvalidOperationException(String.Format(
                                "Script &b{0}&S has save permission of {1}, but its package &b{2}&S has no +. Therefore, an os script group cannot be determined.",
                                scriptName.ToLower()+Script.EXT, perms.save, varName.ToLower()));
                    }

                    string scriptOsGroup = scriptName.Substring(0, scriptPlus+1); // os/girl+
                    string varOsGroup    =    varName.Substring(1, varPlus     ); // os/girl+

                    if (scriptOsGroup != varOsGroup) {
                        throw new InvalidOperationException(String.Format(
                                "Script &b{0}&S has save permission of {1}, but its package &b{2}&S targets a script that does not belong to its os script group.",
                                scriptName.ToLower()+Script.EXT, perms.save, varName.ToLower()));
                    }
                }
                //os map group matches for script and variable name OR this script has Save.Global permissions. Return qualified variable name as-is.
                return varName;
            }

            return (SavedScriptData.prefixedMarker + scriptName + "_" + varName);
        }

        /// <summary>
        /// Throws if stringName is saved package and perms are incompatible
        /// </summary>
        public string GetString(string stringName, RunnerPerms perms, string scriptName) {
            bool saved;
            stringName = ValidateStringName(stringName, perms, scriptName, out saved); //OK to throw as outer callers deal with this

            var dict = saved ? savedData.values : strings;
            string value = "";
            string dicValue;
            lock (packagesLocker) {
                if (dict.TryGetValue(stringName, out dicValue)) { value = dicValue; }
            }
            return value;
        }
        /// <summary>
        /// Throws if stringName is saved package and perms are incompatible
        /// </summary>
        public void SetString(string stringName, string value, RunnerPerms perms, string scriptName) {
            bool saved;
            stringName = ValidateStringName(stringName, perms, scriptName, out saved); //OK to throw as outer callers deal with this

            var dict = saved ? savedData.values : strings;

            lock (packagesLocker) {
                dict[stringName] = value;
            }
        }


        public bool HasItem(string itemName, RunnerPerms perms) { return perms.usesSlashItems ? OsHasItem(itemName) : ModHasItem(itemName); }
        public void GiveItem(string itemName, RunnerPerms perms) { if (perms.usesSlashItems) { OsGiveItem(itemName); } else { ModGiveItem(itemName); } }
        public void TakeItem(string itemName, RunnerPerms perms) { if (perms.usesSlashItems) { OsTakeItem(itemName); } else { ModTakeItem(itemName); } }

        private bool ModHasItem(string itemName) {
            try {
                return new Item(itemName).OwnedBy(p.name);
            } catch (System.ArgumentException) {
                return false;
            }
        }
        private void UseAsMB(Command cmd, string args) {
            CommandData data = default(CommandData); data.Context = CommandContext.MessageBlock;
            cmd.Use(p, args, data);
        }
        private void ModGiveItem(string itemName) {
            UseAsMB(Core.stuffCmd, "obsoleteArg" + " get " + itemName.ToUpper());
        }
        private void ModTakeItem(string itemName) {
            UseAsMB(Core.stuffCmd, "obsoleteArg" + " take " + itemName.ToUpper());
        }

        //#region OS
        public void DisplayItems() {
            if (osItems.Count == 0) { p.Message("&cYou have no items! &SDid you mean to use &b/stuff&S?"); return; }

            string[] allItems = new string[osItems.Count];
            int i = 0;
            foreach (KeyValuePair<string, bool> entry in osItems) {
                allItems[i] = "&a" + entry.Key.Replace('_', ' ');
                i++;
            }
            p.Message("&eYour items:");
            p.Message("&f> " + String.Join(" &8• ", allItems));
            p.Message("Notably, items are different from &T/stuff&S because they will disappear if you leave this map.");
        }

        bool OsHasItem(string itemName) { return osItems.ContainsKey(itemName.ToUpper()); }
        void OsGiveItem(string itemName) {
            itemName = itemName.ToUpper();
            if (osItems.ContainsKey(itemName)) { return; } //they already have this item
            osItems[itemName] = true;
            p.Message("You found an item: &a{0}&S!", itemName.Replace('_', ' '));
            p.Message("Check what items you have with &a/Items&S.");
        }
        void OsTakeItem(string itemName) {
            itemName = itemName.ToUpper();
            if (osItems.Remove(itemName)) {
                p.Message("&a{0}&S was removed from your items.", itemName.Replace('_', ' '));
            }
        }
        //#endregion

    }

    public class PersistentAnnouncements : IScriptDataComponent {

        static Scheduler scheduler;
        static SchedulerTask task;
        public static void PluginLoad() {
            scheduler = new Scheduler("PersistentAnnouncementsScheduler");
            task = scheduler.QueueRepeat(PersistAll, null, TimeSpan.FromSeconds(4));
        }
        public static void PluginUnload() {
            scheduler.Cancel(task);
        }
        public static void PersistAll(SchedulerTask task) {
            Player[] players = PlayerInfo.Online.Items;
            foreach (Player p in players) {
                ScriptData sd = Core.GetScriptData(p);
                sd.persistentAnnouncements.Persist();
            }
        }

        Player p;
        
        const int AnnouncementFieldsCount = 3;
        string[] fields = new string[AnnouncementFieldsCount];
        readonly object locker = new object();
        public PersistentAnnouncements(Player p) {
            this.p = p;
            for (int i = 0; i < fields.Length; i++) { fields[i] = ""; }
        }
        public void UpdatePlayerReference(Player p) {
            this.p = p;
        }
        public void SendAnnouncement(CpeMessageType type, string message) {
            int i = (int)type - (int)CpeMessageType.Announcement;
            lock (locker) {
                fields[i] = message;
                SendAnnounce(i);
            }
        }
        void Persist() {
            lock(locker) {
                for (int i = 0; i < fields.Length; i++) {
                    if (fields[i] == "") { continue; }
                    SendAnnounce(i);
                }
            }
        }
        void SendAnnounce(int i) {
            p.SendCpeMessage((CpeMessageType)((int)CpeMessageType.Announcement + i), fields[i], ScriptRunner.CpeMessagePriority);
        }
        public void Reset() {
            lock (locker) {
                for (int i = 0; i < fields.Length; i++) {
                    fields[i] = "";
                    SendAnnounce(i);
                }
            }
        }
    }

    public class Hotkeys : IScriptDataComponent {

        public static bool IsNumberKey(int keyCode) {
            return keyCode >= 2 && keyCode <= 11;
        }

        static readonly Dictionary<string, int> keyCodes
            = new Dictionary<string, int>
        {
            { "NONE",         0   },
            { "ESCAPE",       1   },
            { "1",            2   },
            { "2",            3   },
            { "3",            4   },
            { "4",            5   },
            { "5",            6   },
            { "6",            7   },
            { "7",            8   },
            { "8",            9   },
            { "9",            10  },
            { "0",            11  },
            { "MINUS",        12  },
            { "EQUALS",       13  },
            { "BACK",         14  },
            { "TAB",          15  },
            { "Q",            16  },
            { "W",            17  },
            { "E",            18  },
            { "R",            19  },
            { "T",            20  },
            { "Y",            21  },
            { "U",            22  },
            { "I",            23  },
            { "O",            24  },
            { "P",            25  },
            { "LBRACKET",     26  },
            { "RBRACKET",     27  },
            { "RETURN",       28  },
            { "LCONTROL",     29  },
            { "A",            30  },
            { "S",            31  },
            { "D",            32  },
            { "F",            33  },
            { "G",            34  },
            { "H",            35  },
            { "J",            36  },
            { "K",            37  },
            { "L",            38  },
            { "SEMICOLON",    39  },
            { "APOSTROPHE",   40  },
            { "GRAVE",        41  },
            { "LSHIFT",       42  },
            { "BACKSLASH",    43  },
            { "Z",            44  },
            { "X",            45  },
            { "C",            46  },
            { "V",            47  },
            { "B",            48  },
            { "N",            49  },
            { "M",            50  },
            { "COMMA",        51  },
            { "PERIOD",       52  },
            { "SLASH",        53  },
            { "RSHIFT",       54  },
            { "MULTIPLY",     55  },
            { "LMENU",        56  },
            { "SPACE",        57  },
            { "CAPITAL",      58  },
            { "F1",           59  },
            { "F2",           60  },
            { "F3",           61  },
            { "F4",           62  },
            { "F5",           63  },
            { "F6",           64  },
            { "F7",           65  },
            { "F8",           66  },
            { "F9",           67  },
            { "F10",          68  },
            { "NUMLOCK",      69  },
            { "SCROLL",       70  },
            { "NUMPAD7",      71  },
            { "NUMPAD8",      72  },
            { "NUMPAD9",      73  },
            { "SUBTRACT",     74  },
            { "NUMPAD4",      75  },
            { "NUMPAD5",      76  },
            { "NUMPAD6",      77  },
            { "ADD",          78  },
            { "NUMPAD1",      79  },
            { "NUMPAD2",      80  },
            { "NUMPAD3",      81  },
            { "NUMPAD0",      82  },
            { "DECIMAL",      83  },
            { "F11",          87  },
            { "F12",          88  },
            { "F13",          100 },
            { "F14",          101 },
            { "F15",          102 },
            { "F16",          103 },
            { "F17",          104 },
            { "F18",          105 },
            { "KANA",         112 },
            { "F19",          113 },
            { "CONVERT",      121 },
            { "NOCONVERT",    123 },
            { "YEN",          125 },
            { "NUMPADEQUALS", 141 },
            { "CIRCUMFLEX",   144 },
            { "AT",           145 },
            { "COLON",        146 },
            { "UNDERLINE",    147 },
            { "KANJI",        148 },
            { "STOP",         149 },
            { "AX",           150 },
            { "UNLABELED",    151 },
            { "NUMPADENTER",  156 },
            { "RCONTROL",     157 },
            { "SECTION",      167 },
            { "NUMPADCOMMA",  179 },
            { "DIVIDE",       181 },
            { "SYSRQ",        183 },
            { "RMENU",        184 },
            { "FUNCTION",     196 },
            { "PAUSE",        197 },
            { "HOME",         199 },
            { "UP",           200 },
            { "PRIOR",        201 },
            { "LEFT",         203 },
            { "RIGHT",        205 },
            { "END",          207 },
            { "DOWN",         208 },
            { "NEXT",         209 },
            { "INSERT",       210 },
            { "DELETE",       211 },
            { "CLEAR",        218 },
            { "LMETA",        219 },
            { "RMETA",        220 },
            { "APPS",         221 },
            { "POWER",        222 },
            { "SLEEP",        223 }
        };

        public static void GetKeyCode(string search, out string name, out int keyCode) {
            search = search.ToUpper();
            if (!keyCodes.TryGetValue(search, out keyCode)) { name = null; keyCode = -1; return; }
            name = search;
        }
        public static string GetKeyName(int keyCode) {
            foreach (var pair in keyCodes) {
                if (pair.Value == keyCode) { return pair.Key; }
            }
            return null;
        }
        public bool FindKeyCode(string name, out int keyCode) {
            int matches;
            keyCode = -1;
            var pair = Matcher.Find(p, name, out matches, keyCodes,
                                       null, pairNameGet => pairNameGet.Key, pairItemFormatter => pairItemFormatter.Key, "key names");

            if (matches != 1) {
                p.Message("&HYou can find a list of key names here:");
                p.Message(Core.KeyCodeDocsURL);
                return false;
            }

            keyCode = pair.Value;
            return true;
        }
        public static string FullAction(string content, bool repeatable) {
            string cmd = repeatable ? "inputAsync" : "input";
            return "/" + cmd + " " + content + "◙";
        }
        public static byte GetModifiers(string modifierArgs) {
            byte ctrlFlag = (byte)(modifierArgs.Contains("ctrl") ? 1 : 0);
            byte shiftFlag = (byte)(modifierArgs.Contains("shift") ? 2 : 0);
            byte altFlag = (byte)(modifierArgs.Contains("alt") ? 4 : 0);
            return (byte)(ctrlFlag | shiftFlag | altFlag);
        }

        private Player p;
        private List<Hotkey> hotkeys = new List<Hotkey>();
        public Keybinds keybinds;
        public bool anyConflict = false;
        public Hotkeys(Player p) {
            this.p = p;
            keybinds = new Keybinds(p, this);
        }
        public void UpdatePlayerReference(Player p) { this.p = p; keybinds.UpdatePlayerReference(p); }

        public static int GetKeyCode(Player p, string keyName) {
            int code = 0;
            if (!keyCodes.TryGetValue(keyName.ToUpper(), out code)) {
                p.Message("&cUnrecognized key name \"{0}\". Please see "+Core.KeyCodeDocsURL+" for valid key names.", keyName);
                p.Message("&bRemember to use the NAME of the key and not a numerical code/value!");
            }
            return code;
        }
        public Hotkey GetHotKey(int keyCode) {
            foreach (Hotkey hotkey in hotkeys) {
                if (hotkey.keyCode == keyCode) { return hotkey; }
            }
            return null;
        }


        /// <summary>
        /// Static version of hotkey.Define for use by other plugins
        /// </summary>
        public static void DefineFor(Player p, string action, string fullAction, int keyCode, byte modifiers) {
            Core.GetScriptData(p).hotkeys.Define(action, fullAction, keyCode, modifiers);
        }
        /// <summary>
        /// Static version of hotkey.Undefine for use by other plugins
        /// </summary>
        public static void UndefineFor(Player p, int keyCode, byte modifiers) {
            Core.GetScriptData(p).hotkeys.Undefine(keyCode, modifiers);
        }
        /// <summary>
        /// Used in script action. Respects keybinds
        /// </summary>
        public void Define(string action, string fullAction, int keyCode, byte modifiers) {

            Hotkey hotkey = new Hotkey(action, fullAction, keyCode, modifiers, keybinds);
            foreach (Hotkey other in hotkeys) {
                if (hotkey.Equals(other)) { return; } //This hotkey was already defined, don't add it to list of defined hotkeys
            }
            hotkeys.Add(hotkey);
            hotkey.Define(p);
        }
        /// <summary>
        /// Used in script action. Respects keybinds
        /// </summary>
        public void Undefine(int keyCode, byte modifiers) {
            Hotkey hotkey = GetHotkey(keyCode, modifiers);
            if (hotkey == null) {
                return;
            }
            hotkey.Undefine(p);
            hotkeys.Remove(hotkey);
        }

        public void UndefineAll() {
            foreach (Hotkey hotkey in hotkeys) {
                hotkey.Undefine(p);
            }
        }
        public void DefineAll() {
            foreach (Hotkey hotkey in hotkeys) {
                hotkey.Define(p);
            }
        }
        Hotkey GetHotkey(int keyCode, byte modifiers) {
            foreach (Hotkey hotkey in hotkeys) {
                if (hotkey.keyCode == keyCode && hotkey.modifiers == modifiers) { return hotkey; }
            }
            return null;
        }

        public void Reset() {
            UndefineAll();
            hotkeys.Clear();
            anyConflict = false;
        }
        public void ShowCurrent() {
            if (hotkeys.Count == 0) {
                p.Message("&e{0} doesn't use any hotkeys.", p.level.name);
                return;
            }
            List<string> used = new List<string>();
            foreach (Hotkey hotkey in hotkeys) {
                if (!used.Contains(hotkey.keyName)) { used.Add(hotkey.Describe()); }
            }
            p.Message("{0} is using these hotkeys:", p.level.name);
            p.MessageLines(used);
            //p.Message("&b{0}&S", used.Join("&S, &b"));
        }
        public void DescribeConflicts() {
            List<Tuple<int, BindPair, Hotkey>> conflicts = new List<Tuple<int, BindPair, Hotkey>>();

            foreach (Hotkey hotkey in hotkeys) {
                if (hotkey.IsRebound()) { continue; }

                int bindOneDex;
                BindPair bindPair = keybinds.BindPointingTo(hotkey.keyCode, out bindOneDex);
                if (bindPair == null) { continue; }
                anyConflict = true;
                conflicts.Add(new Tuple<int, BindPair, Hotkey>(bindOneDex, (BindPair)bindPair, hotkey));
            }
            if (conflicts.Count == 0) {
                if (anyConflict) { p.Message("&aAll keybind conflicts have been resolved."); anyConflict = false; }
                return;
            }

            foreach (var tuple in conflicts) {
                p.Message("&WKeybind [{0}] {1} &Wconflicts with {2}", tuple.Item1, tuple.Item2.Describe(), tuple.Item3.Describe());
            }
            p.Message("&WYou can change bindings or unbind to resolve {0}.", conflicts.Count == 1 ? "this conflict" : "these conflicts");
        }
    }
    public class Hotkey {
        public readonly string keyName;
        public readonly string action;
        public readonly int keyCode;
        public readonly byte modifiers;
        private Keybinds keybinds;

        public bool Equals(Hotkey other) {
            return other.keyCode == this.keyCode && other.modifiers == this.modifiers;
        }
        public string Describe() {
            return string.Format("&b{0} &S( {1} )", keyName, action);
        }

        public bool IsRebound() {
            return keyCode != keybinds.Filter(keyCode);
        }

        readonly string fullAction;
        public Hotkey(string action, string fullAction, int keyCode, byte modifiers, Keybinds keybinds) {
            this.action = action;
            this.fullAction = fullAction; this.keyCode = keyCode; this.modifiers = modifiers;
            this.keyName = Hotkeys.GetKeyName(keyCode);
            this.keybinds = keybinds;
        }
        public void Define(Player p) {
            int filtered = keybinds.Filter(keyCode);
            p.Send(Packet.TextHotKey("NAS hotkey", fullAction, filtered, modifiers, true));
        }
        public void Undefine(Player p) {
            int filtered = keybinds.Filter(keyCode);
            p.Send(Packet.TextHotKey("", "", filtered, modifiers, true));
        }
    }

    public class KeyBind {
        public readonly string keyName;
        public readonly int keyCode;
        public KeyBind(int code) {
            this.keyCode = code;
            this.keyName = Hotkeys.GetKeyName(code);
        }
        public bool Equals(KeyBind other) {
            return other.keyCode == this.keyCode;
        }
    }
    public class BindPair {
        public KeyBind Key;
        public KeyBind Value;
        public BindPair(KeyBind key, KeyBind value) {
            this.Key = key; this.Value = value;
        }
        public string Describe() {
            return string.Format("{0} to {1}", Key.keyName, Value.keyName);
        }
    }

    public class Keybinds {
        const string SAVEPATH = "plugins/nas/";
        const string PATH = SAVEPATH + "playerkeybinds.txt";
        static PlayerExtList saved;
        public static void PluginLoad() {
            if (!Directory.Exists(SAVEPATH)) { Directory.CreateDirectory(SAVEPATH); }

            saved = PlayerExtList.Load(PATH);
        }

        public int Filter(int original) {
            foreach (BindPair pair in binds) {
                if (pair.Key.keyCode == original) { return pair.Value.keyCode; }
            }
            return original;
        }
        public BindPair BindPointingTo(int keyCode, out int bindOnedex) {
            for (int i = 0; i < binds.Count; i++) {
                BindPair pair = binds[i];
                if (pair.Value.keyCode == keyCode) { bindOnedex = i + 1; return pair; }
            }
            bindOnedex = -1;
            return null;
        }
        public void SaveBinds() {
            StringBuilder b = new StringBuilder();
            //3,4|5,6|
            for (int i = 0; i < binds.Count; i++) {
                BindPair pair = binds[i];
                b.Append(pair.Key.keyCode.ToString());
                b.Append(',');
                b.Append(pair.Value.keyCode.ToString());
                if (i < binds.Count - 1) {
                    b.Append('|');
                }
            }
            string data = b.ToString();
            saved.Update(p.name, data);
            saved.Save();
        }

        Player p;
        Hotkeys hotkeys;
        //Not thread safe. LOL!
        List<BindPair> binds = new List<BindPair>();
        public int bindsCount { get { return binds.Count; } }
        public Keybinds(Player p, Hotkeys hotkeys) {
            this.p = p;
            this.hotkeys = hotkeys;
            string data = saved.Get(p.name);
            if (string.IsNullOrEmpty(data)) { return; }

            //Load the pairs
            string[] pairs = data.Split(ScriptRunner.pipeChar);
            foreach (string pair in pairs) {
                string[] bits = pair.Split(new char[] { ',' });
                if (bits.Length != 2) { continue; }
                int key;
                int value;

                if (!NumberParser.TryParseInt(bits[0], out key)) { continue; }
                if (!NumberParser.TryParseInt(bits[1], out value)) { continue; }

                binds.Add(new BindPair(new KeyBind(key), new KeyBind(value)));
            }
        }
        public void UpdatePlayerReference(Player p) { this.p = p; }

        public void SetBind(int original, int custom) {
            if (original == custom) { p.Message("The new key bind can't be the same as the original key."); return; }

            if (Hotkeys.IsNumberKey(original) || Hotkeys.IsNumberKey(custom)) {
                p.Message("&WNumber keys are reserved for the game's hotbar, so they cannot be used for hotkeys or rebinded hotkeys.");
                p.Message("If your keyboard has a numpad, you can try NUMPAD[number] instead.");
                return;
            }

            KeyBind ogBind = new KeyBind(original);
            KeyBind customBind = new KeyBind(custom);

            int iExisting = GetIndexWithKey(ogBind);
            if (iExisting != -1) {
                BindPair conflict = binds[iExisting];

                //trying to set e.g. from E->U to E->K
                if (conflict.Key.keyCode == original) {
                    RemoveBind(iExisting, true);
                    SetBind(original, custom);
                    return;
                }

                p.Message("You already have &b{0} &Sset to &b{1}&S.", conflict.Key.keyName, conflict.Value.keyName);
                p.Message("Remove binds with &T/keybind remove [key]");
                return;
            }

            hotkeys.UndefineAll(); //Undefine, targeting any previously set keybinds

            string described = Describe(ogBind);
            p.Message("Updated keybinds: {0} &Sis now bound to &b{1}", described, customBind.keyName);
            binds.Add(new BindPair(ogBind, customBind));
            hotkeys.DescribeConflicts();

            hotkeys.DefineAll(); //Redefine with new keybinds
        }
        int GetIndexWithKey(params KeyBind[] others) {
            for (int i = 0; i < binds.Count; i++) {
                BindPair pair = binds[i];
                foreach (KeyBind other in others) {
                    if (pair.Key.Equals(other)) { return i; }
                }
            }
            return -1;
        }

        public void RemoveBind(int index, bool rebinding = false) {
            if (index >= binds.Count || index < 0) {
                p.Message("You don't have any personal keybind at slot {0}", index);
                return;
            }

            hotkeys.UndefineAll(); //Undefine, targeting any previously set keybinds

            BindPair removed = binds[index];
            string described = Describe(removed.Key);
            p.Message("Updated keybinds: {0} &Sis no longer bound to &b{1}", described, removed.Value.keyName);
            binds.RemoveAt(index);
            if (!rebinding) { hotkeys.DescribeConflicts(); }

            hotkeys.DefineAll(); //Redefine with new keybinds
        }

        public string Describe(KeyBind originalBind) {
            Hotkey hotkey = hotkeys.GetHotKey(originalBind.keyCode);
            string described;
            if (hotkey == null) {
                described = String.Format("&b{0}", originalBind.keyName);
            } else {
                described = hotkey.Describe();
            }
            return described;
        }
        public void ListBinds() {
            hotkeys.ShowCurrent();
            if (binds.Count == 0) {
                p.Message("You haven't set any personal keybinds.");
                return;
            }
            p.Message("&eYour personal global keybinds:");
            for (int i = 0; i < binds.Count; i++) {
                BindPair pair = binds[i];

                string described = Describe(pair.Key);
                p.Message("[&a{0}&S] {1} &Sis bound to &b{2}", (i + 1), described, pair.Value.keyName);

            }
            hotkeys.DescribeConflicts();
        }
    }
    public class KeybindCommand : Command2 {
        public override string name { get { return "Keybind"; } }
        public override string shortcut { get { return ""; } }
        public override bool MessageBlockRestricted { get { return true; } }
        public override string type { get { return "other"; } }
        public override bool museumUsable { get { return true; } }
        public override LevelPermission defaultRank { get { return LevelPermission.Guest; } }
        public override CommandAlias[] Aliases {
            get {
                return new[] {
                    new CommandAlias("Keybinds", "list")
                };
            }
        }

        static string[] listHelp = new string[] {
                "&T/Keybind list",
                "&H Lists the current level hotkeys and your personal keybinds.",
            };
        static string[] bindHelp = new string[] {
                "&T/Keybind bind [key] [new key]",
                "&H Binds the action associated with [key]",
                "&H To use [new key] instead.",
            };
        static string[] unbindHelp = new string[] {
                "&T/Keybind unbind [number]",
                "&H Removes a keybind by number.",
                "&H Use &T/keybind list &Hto see your keybind list numbers."
            };

        static List<SubCommand> subs = new List<SubCommand>() {
                new SubCommand("list",     UseList, listHelp  , false, null),
                new SubCommand("bind",     UseBind, bindHelp  , false, new string[] { "add" } ),
                new SubCommand("unbind", UseUnbind, unbindHelp, false, new string[] { "remove" }),
            };
        static SubCommandGroup group = new SubCommandGroup("keybind", subs);
        public override void Use(Player p, string message, CommandData data) {
            if (message.Length == 0) { Help(p); return; }
            group.Use(p, message);
        }
        static void UseBind(Player p, string message) {
            string[] args = message.SplitSpaces();
            if (args.Length != 2) { p.Message("You must specify the original key and the new key bind."); return; }

            ScriptData data = Core.GetScriptData(p);
            int keyCode, other;
            if (!data.hotkeys.FindKeyCode(args[0], out keyCode)) { return; }
            if (!data.hotkeys.FindKeyCode(args[1], out other)) { return; }
            data.hotkeys.keybinds.SetBind(keyCode, other);
        }
        static void UseUnbind(Player p, string message) {
            if (message.Length == 0) {
                p.Message("You must specify a keybind list number to unbind");
                p.Message(unbindHelp[2]);
                return;
            }

            ScriptData data = Core.GetScriptData(p);
            if (data.hotkeys.keybinds.bindsCount == 0) {
                p.Message("You have no keybinds to unbind.");
                return;
            }
            int oneDex = 1;
            if (!CommandParser.GetInt(p, message, "keybind list number", ref oneDex, 1, data.hotkeys.keybinds.bindsCount)) {
                p.Message("Use &T/keybind list &Sto see your keybind list numbers.");
                return;
            }
            data.hotkeys.keybinds.RemoveBind(oneDex - 1);
        }
        static void UseList(Player p, string message) {
            ScriptData data = Core.GetScriptData(p);
            data.hotkeys.keybinds.ListBinds();
        }
        public override void Help(Player p) {
            p.Message("%T/Keybind");
            p.Message("%HSome adventure maps use hotkeys.");
            p.Message("%HThis command allows you to personalize them.");
            p.MessageLines(listHelp);
            p.MessageLines(bindHelp);
            p.MessageLines(unbindHelp);
        }
    }

    public static class CommandParser2 {
        /// <summary> Attempts to parse the 3 given arguments as coordinates. </summary>
        public static bool GetCoords(Player p, string[] args, int argsOffset, ref Vec3F32 P) {
            return
                GetCoord(p, args[argsOffset + 0], "X coordinate", ref P.X) &&
                GetCoord(p, args[argsOffset + 1], "Y coordinate", ref P.Y) &&
                GetCoord(p, args[argsOffset + 2], "Z coordinate", ref P.Z);
        }

        static bool GetCoord(Player p, string arg, string axis, ref float value) {
            bool relative = arg.Length > 0 && arg[0] == '~';
            if (relative) arg = arg.Substring(1);
            // ~ should work as ~0
            if (relative && arg.Length == 0) return true;

            float cur = value;
            value = 0;

            if (!CommandParser.GetReal(p, arg, axis, ref value)) return false;
            if (relative) value += cur;
            return true;
        }
    }

    public static class NumberParser {

        static NumberStyles intStyle = NumberStyles.AllowLeadingSign;
        static NumberStyles doubleStyle = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        public static bool TryParseInt(string arg, out int value) {
            return Int32.TryParse(arg, intStyle, CultureInfo.InvariantCulture, out value);
        }
        public static bool TryParseDouble(string arg, out double value) {
            return double.TryParse(arg, doubleStyle, CultureInfo.InvariantCulture, out value);
        }
    }
    public static class Extensions {

        /// <summary>
        /// Returns input with curly braces escaped such that they do not get formatted via string.Format.
        /// </summary>
        public static string EscapeCurlyBraces(this string input) {
            return input.Replace("{", "{{").Replace("}", "}}");
        }


        public static List<string> MatchingKeys<T>(Dictionary<string, T> dict, string keyword) {
            var keys = dict.Keys.ToList();
            return Wildcard.Filter(keys, keyword, key => key);
        }

        /// <summary>
        /// Clears the dictionary of any keys that are *not* matched.
        /// </summary>
        public static void Filter<T>(ref Dictionary<string, T> dict, string matcher) {
            if (matcher.Length == 0) return;
            List<string> keysToKeep = MatchingKeys(dict, matcher);
            Dictionary<string, T> filtered = new Dictionary<string, T>();

            foreach (string keeper in keysToKeep) {
                filtered[keeper] = dict[keeper];
            }
            dict = filtered;
        }

        /// <summary>
        /// Clears the dictionary of any keys that are matched. If matcher is zero-length, all elements are cleared.
        /// </summary>
        public static void Clear<T>(this Dictionary<string, T> dict, string matcher) {
            if (matcher.Length == 0) { dict.Clear(); return; }
            List<string> keysToRemove = MatchingKeys(dict, matcher);
            foreach (string key in keysToRemove) {
                //p.Message("removing key {0}", key);
                dict.Remove(key);
            }
        }

    }

}