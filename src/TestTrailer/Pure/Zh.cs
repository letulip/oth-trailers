using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace TestTrailer
{
    // Spec 58: the lines on the screen in Simplified Chinese. Every line the player sees goes through Look.Say, on the host
    // and on a guest alike (a guest shows the host's English answer), so the line is put into Chinese there, by its English:
    // each entry is the English with {names} for what changes and the Chinese with the same {names}. {reason} is one of
    // the reasons below, put into Chinese by the same entries; {livery} a livery's name. A line no entry matches stays
    // English. The IDs are the translation sheet's («Overland Trailers»), our own first draft from 13 December 2026,
    // with the game's own words (its zh-Hans tables): 拖车钩 tow bar, 修理包 repair kit, 兴趣点 point of interest,
    // 小屋 cabin, 涂装 livery, 主机 host, 梯子 ladder, 车顶 roof, 工具 tools.
    internal static class Zh
    {
        internal sealed class Entry
        {
            public string Id, English, Chinese;
            public Regex Pattern;
        }

        // the order counts: the first entry that matches the whole line wins
        private static readonly string[,] Table =
        {
            // 1. Hitching, unhitching, parking (the key's answers)
            { "ot.hitched", "Trailer {size} hitched", "拖车{size}已挂上" },
            { "ot.parked.size", "Trailer {size} parked", "拖车{size}已停放" },
            { "ot.parked", "Trailer parked: {key} – hitch, Ctrl+{key2} twice – remove", "拖车已停放：{key} – 挂上，按两次 Ctrl+{key2} – 移除" },
            { "ot.unhitched", "Trailer unhitched and parked: {reason}", "拖车已脱钩并停放：{reason}" },
            { "ot.size", "Trailer size {size}", "拖车尺寸 {size}" },
            { "ot.removed", "Trailer removed", "拖车已移除" },
            { "ot.remove.again", "Ctrl+{key} again within 3 s removes your trailer", "3秒内再按一次 Ctrl+{key} 将移除你的拖车" },
            { "ot.none", "No trailer of yours", "你还没有拖车" },
            { "ot.nocar", "No car of yours found", "找不到你的车" },
            { "ot.hitched.other", "Your trailer is hitched to '{car}'", "你的拖车挂在“{car}”上" },
            { "ot.far.map", "Your trailer is parked on another map ('{map}'); Ctrl+{key} removes it", "你的拖车停在另一张地图（“{map}”）上；按 Ctrl+{key} 移除" },
            { "ot.far.where", "Your trailer is parked elsewhere (Ctrl+{key} removes it)", "你的拖车停在别处（按 Ctrl+{key} 移除）" },
            { "ot.far", "Your trailer is parked {metres} m away (Ctrl+{key} removes it)", "你的拖车停在{metres}米外（按 Ctrl+{key} 移除）" },
            { "ot.stop.unhitch", "Stop the car to unhitch", "停车后才能脱钩" },
            { "ot.stop.hitch", "Stop the car to hitch", "停车后才能挂上" },
            { "ot.stop.trailer", "Stop the car for the trailer", "停车后才能放置拖车" },
            { "ot.inline", "Turn the car in line with the trailer to hitch", "把车与拖车对正后才能挂上" },
            { "ot.backup", "Back up to the coupling: {across} m across, {height} m high", "倒车靠近拖车钩：横向差{across}米，高度差{height}米" },
            { "ot.held.hitch", "The trailer is held still until its wheels find the ground: no hitching yet", "拖车会保持不动，直到车轮接触地面：暂时不能挂上" },
            { "ot.held", "The trailer is held still until its wheels find the ground", "拖车会保持不动，直到车轮接触地面" },
            { "ot.key.hitch", "{key} – hitch", "{key} – 挂上" },
            { "ot.leans", "The car leans too far for the trailer", "车辆倾斜过大，无法放置拖车" },
            { "ot.size.drive", "Drive a car of yours to change the size", "驾驶自己的车才能更换尺寸" },
            // 2. Why a trailer cannot be put behind the car
            { "ot.cannot.tow", "This car cannot tow", "这辆车无法拖挂" },
            { "ot.hitch.high", "The hitch is {metres} m too high for this trailer", "拖车钩对这辆拖车来说高了{metres}米" },
            { "ot.hitch.low", "The hitch is {metres} m too low for this trailer", "拖车钩对这辆拖车来说低了{metres}米" },
            { "ot.ground.behind", "No ground behind the car for the trailer", "车后没有能放拖车的地面" },
            { "ot.uneven", "The ground behind the car is too uneven", "车后的地面太不平整" },
            { "ot.ground.wheels", "No ground under the trailer's wheels", "拖车车轮下没有地面" },
            { "ot.ground.under", "No ground under the trailer", "拖车下方没有地面" },
            { "ot.room.was", "No room for your trailer where it was", "拖车原来的位置没有空间" },
            { "ot.room", "No room for the trailer: {what}", "没有空间放置拖车：{what}" },
            { "ot.failed.hitch", "Hitching failed (see the log)", "挂接失败（详见日志）" },
            { "ot.failed", "Trailer failed (see the log)", "拖车出错（详见日志）" },
            { "ot.physics.none", "Test trailer: no physics step found", "拖车：找不到物理步进" },
            { "ot.physics.join", "Test trailer: could not join the physics step", "拖车：无法加入物理步进" },
            // 3. Co-op
            { "ot.coop.session", "No game session for the trailer", "没有可用于拖车的游戏会话" },
            { "ot.coop.client", "Towing is solo/host only for now", "目前只有单人或主机可以拖挂" },
            { "ot.coop.host", "Towing is the host's here", "这里的拖挂由主机负责" },
            { "ot.coop.wait", "Not in the session yet: press again in a moment", "尚未加入联机：请稍后再按" },
            { "ot.coop.nomod", "The host has no trailer mod: towing is off here", "主机没有安装拖车模组：这里无法拖挂" },
            { "ot.coop.waitmod", "Waiting for the host's trailer mod…", "正在等待主机的拖车模组…" },
            // 4. Why a hitched trailer came off ({reason} of ot.unhitched)
            { "ot.why.destroyed", "the trailer was destroyed", "拖车已被摧毁" },
            { "ot.why.cargone", "the car is gone", "车辆已不在" },
            { "ot.why.force", "the hitch force stayed over {times} times the trailer's weight ({kn} kN) for {seconds} s", "拖车钩受力连续{seconds}秒超过拖车重量的{times}倍（{kn} kN）" },
            { "ot.why.falling", "no wheel on the ground for {seconds} s, falling ({speed} m/s down)", "{seconds}秒内没有车轮着地，正在下坠（每秒{speed}米）" },
            { "ot.why.jackknife", "jackknifed ({angle}° between car and trailer, past the soft stop at {stop}°)", "折叠（车与拖车夹角{angle}°，超过{stop}°的软限位）" },
            { "ot.why.trailer.roof", "the trailer turned over ({angle}° off upright, on its roof)", "拖车翻倒（偏离竖直{angle}°，车顶着地）" },
            { "ot.why.trailer.side", "the trailer turned over (on its side, {angle}° rolled)", "拖车翻倒（侧翻{angle}°）" },
            { "ot.why.car.roof", "the car turned over ({angle}° off upright, on its roof)", "车辆翻倒（偏离竖直{angle}°，车顶着地）" },
            { "ot.why.car.side", "the car turned over (on its side, {angle}° rolled)", "车辆翻倒（侧翻{angle}°）" },
            { "ot.why.coupling", "the trailer's coupling fell {metres} m below the car's hitch", "拖车的挂接头掉到车辆拖车钩下方{metres}米" },
            // 5. The trailer's tools on the game's tools screen (spec 49)
            { "ot.tools.nights", "Trailer: {count} nights left", "拖车：还剩{count}次营火" },
            { "ot.tools.night", "Trailer: {count} night left", "拖车：还剩{count}次营火" },
            { "ot.tools.kits", "Trailer: {count} repair kits left", "拖车：还剩{count}个修理包" },
            { "ot.tools.kit", "Trailer: {count} repair kit left", "拖车：还剩{count}个修理包" },
            { "ot.tools.restocked", "Trailer restocked", "拖车已补给" },
            { "ot.tools.near", "Move within 15 m of your trailer", "请走到拖车15米以内" },
            { "ot.tools.nonights", "No nights left in the trailer: restocked at points of interest and cabins", "拖车里的营火已用完：可在兴趣点和小屋补给" },
            { "ot.tools.nokits", "No repair kits left in the trailer: restocked at points of interest and cabins", "拖车里的修理包已用完：可在兴趣点和小屋补给" },
            // 6. Unfolding at a camp, liveries
            { "ot.own.none", "No trailer of your own here", "这里没有你自己的拖车" },
            { "ot.unfold.stop", "Stop the trailer outdoors to unfold", "请在户外停下拖车再展开" },
            { "ot.unfold.leans", "The trailer leans too far", "拖车倾斜过大" },
            { "ot.unfold.ladder", "No ground in reach of the ladder", "梯子够不到地面" },
            { "ot.unfold.tent", "No room for the roof tent or ladder", "没有空间展开车顶帐篷或梯子" },
            { "ot.unfold.awning.level", "No level ground under the awning", "遮阳篷下没有平整的地面" },
            { "ot.unfold.roof", "No room for the roof", "没有空间展开车顶" },
            { "ot.unfold.awning", "No room for the awning", "没有空间展开遮阳篷" },
            { "ot.unfold.kitchen", "No room for the kitchen", "没有空间展开厨房" },
            { "ot.livery", "Trailer {size} · {livery}", "拖车{size} · {livery}" },
            { "ot.probe.stop", "Stop the car for the probe", "停车后才能探测" },
        };

        // the liveries' names (TrailerLiveries' catalogue) for {livery}
        private static readonly Dictionary<string, string> Liveries = new()
        {
            ["Factory sand"] = "原厂沙色",
            ["Chalk white"] = "粉笔白",
            ["Brick red"] = "砖红",
            ["Forest green"] = "森林绿",
            ["Graphite"] = "石墨灰",
            ["Sand stripes"] = "沙色条纹",
        };

        // the settings file's comments, by the settings' names (the sheet's ot.cfg.<name>)
        private static readonly Dictionary<string, string> Settings = new()
        {
            ["Key"] = "驾驶时拖车的按键：在车后放一辆拖车、让拖车脱钩并停放、挂上停放的拖车；加 Shift 换下一个尺寸（S、M、L）；加 Ctrl 移除拖车",
            ["ProbeKey"] = "驾驶时再次把探测数据写入日志的按键",
            ["LitShader"] = "用 Unity 的普通 URP Lit 着色器绘制车厢，而不是复制车身的材质",
            ["JointHandbrake"] = "停放时，手刹是物理引擎的一个关节（停在一两厘米之内，只有超过轮胎抓地力才会滑动）；false：0.0.42 版每个车轮上的软弹簧",
            ["HitchReach"] = "按键挂上停放的拖车时，车辆拖车钩与拖车挂接头在横向上最远可以相距多少米（0.1 到 1；默认 0.3）。联机时以每个玩家自己的设置为准",
            ["TrailerTools"] = "游戏的工具界面上显示拖车里的营火和修理包；false：不显示",
            ["TrailerNights"] = "拖车 S、M、L 各带多少次营火",
            ["TrailerRepairKits"] = "拖车 S、M、L 各带多少个修理包",
        };

        private static readonly Regex Name = new Regex(@"\{(\w+)\}");
        private static Entry[] _entries;
        private static string _characters;

        internal static Entry[] Entries()
        {
            if (_entries != null)
                return _entries;
            int count = Table.GetLength(0);
            var entries = new Entry[count];
            for (int i = 0; i < count; i++)
            {
                string english = Table[i, 1];
                // the English as a pattern: its words as they are, each {name} any text (as little as fits)
                var pattern = new StringBuilder("^");
                int at = 0;
                foreach (Match m in Name.Matches(english))
                {
                    pattern.Append(Regex.Escape(english.Substring(at, m.Index - at)));
                    pattern.Append("(?<").Append(m.Groups[1].Value).Append(">.+?)");
                    at = m.Index + m.Length;
                }
                pattern.Append(Regex.Escape(english.Substring(at))).Append('$');
                entries[i] = new Entry { Id = Table[i, 0], English = english, Chinese = Table[i, 2], Pattern = new Regex(pattern.ToString()) };
            }
            return _entries = entries;
        }

        // The line in Chinese, or null when no entry matches it
        internal static string Line(string english)
        {
            if (string.IsNullOrEmpty(english))
                return null;
            foreach (var entry in Entries())
            {
                var match = entry.Pattern.Match(english);
                if (!match.Success)
                    continue;
                // the Chinese with each {name} filled (a lambda here would need the nullable attributes the mod's build lacks)
                var line = new StringBuilder();
                int at = 0;
                foreach (Match m in Name.Matches(entry.Chinese))
                {
                    line.Append(entry.Chinese, at, m.Index - at);
                    string name = m.Groups[1].Value, value = match.Groups[name].Value;
                    if (name == "reason")
                        value = Line(value) ?? value;
                    else if (name == "livery" && Liveries.TryGetValue(value, out string livery))
                        value = livery;
                    line.Append(value);
                    at = m.Index + m.Length;
                }
                return line.Append(entry.Chinese, at, entry.Chinese.Length - at).ToString();
            }
            return null;
        }

        // A setting's comment by the setting's name, null for one the sheet does not have
        internal static string Setting(string name) =>
            name != null && Settings.TryGetValue(name, out string text) ? text : null;

        // Every character of the lines past ASCII, for the font check; not the dash, the ellipsis, the degree and the
        // middle dot, which the English has too
        internal static string Characters()
        {
            if (_characters != null)
                return _characters;
            var set = new SortedSet<char>();
            void Add(string text)
            {
                foreach (char c in text)
                    if (c > 0x7F && c != '–' && c != '…' && c != '°' && c != '·')
                        set.Add(c);
            }
            for (int i = 0; i < Table.GetLength(0); i++)
                Add(Table[i, 2]);
            foreach (string text in Liveries.Values)
                Add(text);
            var chars = new char[set.Count];
            set.CopyTo(chars);
            return _characters = new string(chars);
        }
    }
}
