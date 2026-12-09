using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SubGame.Core
{
    /// <summary>One spread of the in-game manual: a page of text on the left, a plate on the right.</summary>
    public sealed class ManualSpread
    {
        /// <summary>Link target for [[text|id]] and the contents page.</summary>
        public string Id;
        /// <summary>The chapter's numeral ("III"); empty on the title spread.</summary>
        public string Numeral;
        public string Title;
        /// <summary>A short line under the title (the title page's subtitle, a chapter's gist).</summary>
        public string Subtitle;
        /// <summary>Body paragraphs in <see cref="ManualMarkup"/>; the first is set without an indent.</summary>
        public string[] Paragraphs;
        /// <summary>The numbered list under the ornamental rule (may be empty).</summary>
        public string[] List;
        /// <summary>The plate's number: BookView shows the texture named T_Manual_Plate_{Plate}_*.</summary>
        public string Plate;
    }

    /// <summary>
    /// The text of the in-game manual (BookView). Every fact is taken from the code and data (the sources are cited in
    /// Docs/Playtest/DecisionLog.md, D-157). Every key is a binding placeholder, never typed out, so the book names what
    /// the input asset binds on the device the player is holding (ManualContentTests checks each one against
    /// SubGameControls.inputactions and that no key is written by hand).
    /// </summary>
    public static class ManualContent
    {
        public static readonly ManualSpread[] Spreads =
        {
            new ManualSpread
            {
                Id = "title", Numeral = "", Title = "Sub Three",
                Subtitle = "A Manual for the Divers of Hadal Rest",
                Paragraphs = new[]
                {
                    "Being a plain account of the station, the boat, the air you breathe, the salvage you bring up and the quota you owe, set down for every crew that signs the Company's ledger.",
                    "Read it before your first dive. It waits on the lectern by the gangway, and in the pause menu wherever you are.",
                },
                List = new[]
                {
                    "[[The Station|station]]",
                    "[[The Boat|boat]]",
                    "[[Diving and the Air Banks|diving]]",
                    "[[Salvage and Selling|salvage]]",
                    "[[The Quota|quota]]",
                    "[[The Sunken Chapel|chapel]]",
                    "[[Diving Together|coop]]",
                    "[[Keys at a Glance|keys]]",
                },
                Plate = "00",
            },
            new ManualSpread
            {
                Id = "station", Numeral = "I", Title = "The Station",
                Subtitle = "Hadal Rest, forty metres down",
                Paragraphs = new[]
                {
                    "[[Hadal Rest]] is a pressurised moon-pool hangar forty metres down. You wake on the port deck beside the pool, where the boat waits in her cradle. While she is in it you breathe the station's air.",
                    "Walk with {move} and look with {look}. Hold {Player/Sprint} to trot and press {Player/Jump} to jump. The dot at the centre of your view brightens when something is in reach, and its tag says what {Player/Interact} will do.",
                    "The Company does its business through five terminals, each with a screen and a receipt printer. Step up and press {Player/Interact}. Move with {ui:move}, choose with {ui:confirm} or a number key, and step away with {ui:back}.",
                },
                List = new[]
                {
                    "Fuel Pump No. 2 sells fuel by the litre and charges the air banks.",
                    "At the Salvage Exchange, Old Marta buys what you bring up.",
                    "The Supply Locker sells patch kits and flare bundles.",
                    "The Workshop patches the hull and fits refits, in the cradle only.",
                    "The Expedition Board sets the course and the difficulty, and closes the audit.",
                },
                Plate = "01",
            },
            new ManualSpread
            {
                Id = "boat", Numeral = "II", Title = "The Boat",
                Subtitle = "The checklist, the helm and the cradle",
                Paragraphs = new[]
                {
                    "The boat carries 200 litres of fuel and air banks that read 200 bar when full. The board beside the gangway blinks the next task in amber and lights each finished one in green.",
                    "At the helm, {axis:Submarine/Throttle} works the throttle, {axis-:Submarine/Yaw} the rudder, {axis:Submarine/Pitch} the planes and {axis:Submarine/Vertical} the ballast. {Submarine/Lights} switches the headlights, {Submarine/Sonar} the sonar, and {Submarine/Exit} stands you up. Hold {Submarine/ReleaseClamps} to release the clamps. The cradle lowers her nine metres, and she is yours.",
                    "On the way home the station's homing bell rings on the hydrophone. Hover under the pool, slowly and in line, and the cradle draws her up. Docking ends the dive.",
                },
                List = new[]
                {
                    "Plot a course at the Expedition Board.",
                    "Fuel for the round trip at Pump No. 2.",
                    "Charge the air banks at the same pump.",
                    "Board the boat by the gangway.",
                    "Take the helm.",
                    "Release the clamps from the helm.",
                    "Dive clear of the pool and follow the course.",
                },
                Plate = "02",
            },
            new ManualSpread
            {
                Id = "diving", Numeral = "III", Title = "Diving and the Air Banks",
                Subtitle = "The collar, the airlock and the air",
                Paragraphs = new[]
                {
                    "Only a ruin with a mooring collar can be dived. Come alongside its quay slowly, and when the dash shows the anchor's window, hold {Submarine/ReleaseClamps}: the collar draws her in. Outside you walk the bottom in lead boots.",
                    "Every diver breathes from the boat's air banks. At the reserve, 50 bar, the recall horn blows three times: come back. If the banks run dry, your bail-out bottle gives you sixty seconds; hold {Player/Wrist} to read it on the wrist gauge. Then you black out, and wake at the station when the boat is home.",
                },
                List = new[]
                {
                    "Moor at the collar.",
                    "In the airlock, shut the inner door behind you.",
                    "Turn the valve to flood it: twelve seconds.",
                    "When the lamp turns green, open the outer hatch.",
                    "Back inside, shut the hatch, drain it (ten seconds) and open the door.",
                },
                Plate = "03",
            },
            new ManualSpread
            {
                Id = "salvage", Numeral = "IV", Title = "Salvage and Selling",
                Subtitle = "What the deep gives up, and what Marta pays",
                Paragraphs = new[]
                {
                    "Salvage is scattered through the ruin at every launch. Look at a piece and press {Player/Interact} to pick it up. You carry four, or one heavy piece in both hands, and the weight slows your step. {Player/Drop} sets down the last piece you took.",
                    "Aboard, stow it through the cargo hatch in the floor of the bay. The hold keeps it between dives and is unloaded only in the dock. Whatever you leave at sea is gone once the boat is home.",
                    "Sell at the Salvage Exchange. Old Marta pays 65% of a piece's value; on audit day the Company pays the full 100%. Every sale counts toward the quota.",
                },
                List = new[]
                {
                    "Common pieces lie near the porch.",
                    "Censers and gauges lie from the nave on.",
                    "Chalices and the compass lie from the chancel on.",
                    "The idol lies only in the crypt.",
                    "The Lectern Eagle waits by the lectern's stump every dive. Lift it with both hands.",
                },
                Plate = "04",
            },
            new ManualSpread
            {
                Id = "quota", Numeral = "V", Title = "The Quota",
                Subtitle = "Three dives, then the audit",
                Paragraphs = new[]
                {
                    "A new ledger opens with $600, 140 litres of fuel and full banks. The Company asks $1,000 in sales from a crew of three or more, $650 from one or two, and every cycle the quota grows.",
                    "A dive counts when the boat comes home. After the third it is audit day: no launches, the Company pays 100%, and you close the audit at the Expedition Board. Meet the quota and you earn 20% overtime on the sales above it. Miss it and the contract is terminated: boat, stores and cargo go back to the Company, and a new ledger opens.",
                    "If the tank runs dry at sea, hold {Submarine/ReleaseClamps} to fire the tow beacon. The tow costs a quarter of your funds, at least $60. The game saves itself.",
                },
                List = new[]
                {
                    "First cycle: $1,000 for three or more on Diver.",
                    "Second cycle: $1,800.",
                    "Third cycle: $3,250.",
                    "Fourth cycle: $5,850.",
                },
                Plate = "05",
            },
            new ManualSpread
            {
                Id = "chapel", Numeral = "VI", Title = "The Sunken Chapel",
                Subtitle = "The Congregation, the lamp and the flare",
                Paragraphs = new[]
                {
                    "The [[Sunken Chapel]] lies 420 metres out, a drowned seminary on the shelf edge; the boat moors about a hundred metres down. Iron stakes and a sagging rope lead from the quay to the chancel.",
                    "Seven hooded stone figures stand inside. On every dive three of them are alive, and nothing marks which. About six minutes after you first moor (on Diver), the fallen bell in the crypt tolls once, and they wake.",
                    "A figure cannot move while a lamp or a flare is on it. Your helmet lamp burns whenever you are in the water, so keep it on them. Unlit, a figure walks toward the nearest diver and takes whoever it reaches. Outside the chapel no one is hunted.",
                    "Flares come six to a bundle at the Supply Locker, and your pouch takes four from the boat's stores. Press {Player/Flare} in open water to toss one. It burns for a minute and holds every figure within eight metres.",
                },
                List = new[]
                {
                    "Light every figure you can see.",
                    "Never turn your back on one in the dark.",
                    "A take blacks you out, and you drop what you carry.",
                },
                Plate = "06",
            },
            new ManualSpread
            {
                Id = "coop", Numeral = "VII", Title = "Diving Together",
                Subtitle = "A crew of two, three or more",
                Paragraphs = new[]
                {
                    "One copy of the game hosts, started with -host. The others join with -client -ip and the host's address. The host keeps the save and runs the rules.",
                    "Each diver has their own pause menu and their own copy of this book, and neither stops the others: in a crew, the world keeps moving. Only the host can start a new expedition.",
                    "One diver takes the helm; the levers and the lights answer anyone aboard. Any crewmate's lamp holds a figure. If divers are still outside, the helm asks twice before the anchor comes up. If the whole crew blacks out at sea, the tow brings everyone home.",
                },
                List = new[]
                {
                    "One or two divers owe 65% of a full crew's quota.",
                    "The quota follows the crew until the cycle's first launch.",
                    "Stand at a terminal to use it.",
                },
                Plate = "07",
            },
            new ManualSpread
            {
                Id = "keys", Numeral = "VIII", Title = "Keys at a Glance",
                Subtitle = "On foot and at the helm",
                Paragraphs = new[]
                {
                    "The keys in this book follow the last device you used. Pick up a pad and these pages show its buttons. Turn the pages with {book:turn} and close the book with {book:close}.",
                },
                List = new[]
                {
                    "Move {move}, look {look}, trot {Player/Sprint}, jump {Player/Jump}.",
                    "Use {Player/Interact}, drop {Player/Drop}, wrist gauge {Player/Wrist}, flare {Player/Flare}.",
                    "In the pool, swim up {Player/Ascend} and down {Player/Descend}. Pause {Player/Pause}.",
                    "Throttle {axis:Submarine/Throttle}, rudder {axis-:Submarine/Yaw}, planes {axis:Submarine/Pitch}, ballast {axis:Submarine/Vertical}.",
                    "Headlights {Submarine/Lights}, sonar {Submarine/Sonar}, leave the helm {Submarine/Exit}.",
                    "Hold {Submarine/ReleaseClamps} for the clamps, the anchor and the tow beacon.",
                },
                Plate = "08",
            },
        };

        /// <summary>The spread with this id, or -1.</summary>
        public static int IndexOf(string id)
        {
            for (int i = 0; i < Spreads.Length; i++)
            {
                if (Spreads[i].Id == id) return i;
            }

            return -1;
        }

        /// <summary>Every text of a spread: title, subtitle, paragraphs and list.</summary>
        public static IEnumerable<string> Texts(ManualSpread s)
        {
            yield return s.Title;
            yield return s.Subtitle;
            foreach (string p in s.Paragraphs) yield return p;
            foreach (string l in s.List) yield return l;
        }
    }

    /// <summary>
    /// The manual's markup. {Map/Action} is the action's binding, {axis:Map/Action} a 1D axis (positive/negative) and
    /// {axis-:Map/Action} the same negative first, {move} and {look} the walking and looking controls, {ui:move},
    /// {ui:confirm} and {ui:back} the menus' and terminals' keys, {book:turn} and {book:close} the book's own.
    /// [[text]] is a place name (set in green) and [[text|id]] a link to the spread with that id.
    /// </summary>
    public static class ManualMarkup
    {
        public enum Kind { Text, Key, Place, Link }

        public struct Token
        {
            public Kind Kind;
            /// <summary>Text, the placeholder's content, the place name or the link's text.</summary>
            public string Value;
            /// <summary>A link's target spread id.</summary>
            public string Target;
        }

        public static readonly string[] UiKeys = { "ui:move", "ui:confirm", "ui:back", "book:turn", "book:close", "move", "look" };

        private static readonly Regex Pattern = new Regex(@"\{([^{}]+)\}|\[\[([^\[\]|]+)(?:\|([^\[\]]+))?\]\]", RegexOptions.Compiled);

        public static List<Token> Parse(string text)
        {
            var tokens = new List<Token>();
            if (string.IsNullOrEmpty(text)) return tokens;
            int at = 0;
            foreach (Match m in Pattern.Matches(text))
            {
                if (m.Index > at) tokens.Add(new Token { Kind = Kind.Text, Value = text.Substring(at, m.Index - at) });
                if (m.Groups[1].Success) tokens.Add(new Token { Kind = Kind.Key, Value = m.Groups[1].Value });
                else if (m.Groups[3].Success) tokens.Add(new Token { Kind = Kind.Link, Value = m.Groups[2].Value, Target = m.Groups[3].Value });
                else tokens.Add(new Token { Kind = Kind.Place, Value = m.Groups[2].Value });
                at = m.Index + m.Length;
            }

            if (at < text.Length) tokens.Add(new Token { Kind = Kind.Text, Value = text.Substring(at) });
            return tokens;
        }

        /// <summary>For a {axis:..} or {axis-:..} or {Map/Action} key: the action path, else null.</summary>
        public static string ActionPath(string key)
        {
            if (key.StartsWith("axis-:")) return key.Substring(6);
            if (key.StartsWith("axis:")) return key.Substring(5);
            return key.Contains("/") && !key.Contains(":") ? key : null;
        }
    }
}
