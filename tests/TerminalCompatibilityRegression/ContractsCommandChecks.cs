using System;
using System.Linq;
using Dawn;
using LethalLevelLoader;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1219 H3/H2: the <c>contractlist</c> command is registered through the terminal keyword
    /// list, renders from the live assignment snapshot on every load, and never takes a word
    /// another owner already holds. While LGU's contract shop is suppressed the plural
    /// <c>contracts</c> (LGU's Interactive Terminal API application) prints the same page, and
    /// HELP names whichever word prints it. The process runs with the ITAPI/LGU fixture
    /// installed (<see cref="LguTerminalFixture"/>). No TerminalStuff/OpenLib assembly exists
    /// in this process, which is the "optional mod absent" case.
    /// </summary>
    internal static class ContractsCommandChecks
    {
        private const string ListHeading = ">CONTRACTLIST\n";
        private const string TakeoverHeading = ">CONTRACTS\n";

        private static SelectableLevel _experimentation, _assurance, _company, _liquidation, _artifice, _lllHidden, _lllLocked,
            _dawnLocked, _lllRemoved, _dawnNative, _noDawnInfo, _echoA, _echoB;

        internal static void Run()
        {
            TestFormatterLine();
            TestContractsListInLevelOrderWithoutEffectLines();
            TestNoContractMoonOmittedAndEmptyListMessage();
            TestNoContractMoonIsOmittedAndSalvageListed();
            TestRegistrationAndRender();
            TestLiveAssignmentRefresh();
            TestSecondTerminalRebindsOneKeyword();
            TestForeignKeywordKeepsWord();
            TestInteractiveApplicationKeepsWord();
            TestDuplicateNames();
            TestOtherNodesUntouched();
            TestTakeoverServesTheListPage();
            TestHelpTracksTakeover();
        }

        /// <summary>Child-process rows for an absent or reshaped ITAPI/LGU install: the
        /// guaranteed word works in every suppression state and HELP never advertises a
        /// takeover that is not installed.</summary>
        internal static void RunUnsupported(ItapiShape shape)
        {
            Terminal terminal = Scene();
            TerminalNode helpPage = AddHelpKeyword(terminal);
            MoonContractsTerminalCommand.Register(terminal);
            TerminalNode page = Owned(terminal).specialKeywordResult;
            Assert(Owned(terminal).word == MoonContractsTerminalCommand.Word, shape + ": the contract list is not on 'contractlist'.");

            foreach (bool suppress in new[] { true, false })
            {
                LguTakeoverRows.Host(suppress);
                string subject = shape + (suppress ? ", shop suppressed" : ", suppression off");
                TerminalNode result = LguTerminalFixture.Submit(terminal, MoonContractsTerminalCommand.Word);
                Assert(ReferenceEquals(result, page), subject + ": 'contractlist' did not print the contract list.");
                MoonContractsTerminalCommand.Refresh(terminal, result);
                AssertContains(result.displayText, "Contract: Pest Control \u2014 Experimentation", subject + " contract list");
                Assert(!ReferenceEquals(LguTerminalFixture.Submit(terminal, MoonContractLguTerminalTakeover.Word), page),
                    subject + ": 'contracts' printed the list without a verified takeover.");

                string help = Help(terminal, helpPage);
                AssertContains(help, ListHeading, subject + " HELP");
                AssertNotContains(help, TakeoverHeading, subject + " HELP");
            }
        }

        private static void TestFormatterLine()
        {
            Assert(MoonContractCatalogueFormatter.FormatContractLine("Pest Control", "Offense")
                == "Contract: Pest Control \u2014 Offense", "shared full-width contract line");
            Assert(MoonContractCatalogueFormatter.FormatContractLine(" ", "Offense") == null
                && MoonContractCatalogueFormatter.FormatContractLine("Pest", null) == null,
                "a blank contract or moon must not print a half line");
            AssertNotContains(MoonContractCatalogueFormatter.FormatContractsCommand(Array.Empty<MoonContractCommandRow>()),
                "Contract:", "an assignment row when no contracts exist");
        }

        private static void TestContractsListInLevelOrderWithoutEffectLines()
        {
            const string row = "[1702-S2b-F-01] contracts are listed in level order with no reward or penalty line";
            Terminal terminal = Scene();
            StartOfRound.Instance.levels = new[] { _echoB, _experimentation, _echoA };
            MoonContractState.Titles[_echoB] = "Survey";
            MoonContractState.Titles[_echoA] = "Defuse";
            MoonContractsTerminalCommand.Register(terminal);
            TerminalNode page = Owned(terminal).specialKeywordResult;
            MoonContractsTerminalCommand.Refresh(terminal, page);

            Assert(page.displayText == "\nCONTRACTS\n\n"
                + "Contract: Survey \u2014 90 Echo\n"
                + "Contract: Pest Control \u2014 Experimentation\n"
                + "Contract: Defuse \u2014 12 Echo\n\n", row + "\n" + page.displayText);
            AssertNotContains(page.displayText, "REWARD", row + " a reward line");
            AssertNotContains(page.displayText, "PENALTY", row + " a penalty line");
        }

        private static void TestNoContractMoonOmittedAndEmptyListMessage()
        {
            const string row = "[1702-S2b-F-02] a no-contract moon stays omitted and an all-no-contract list keeps the empty-list message";
            Terminal terminal = Scene();
            StartOfRound.Instance.levels = new[] { _experimentation, _company, _assurance };
            MoonContractsTerminalCommand.Register(terminal);
            TerminalNode page = Owned(terminal).specialKeywordResult;
            MoonContractsTerminalCommand.Refresh(terminal, page);

            Assert(page.displayText == "\nCONTRACTS\n\n"
                + "Contract: Pest Control \u2014 Experimentation\n"
                + "Contract: Salvage \u2014 Assurance\n\n", row + "\n" + page.displayText);

            StartOfRound.Instance.levels = new[] { _company };
            MoonContractsTerminalCommand.Refresh(terminal, page);
            Assert(page.displayText == "\nCONTRACTS\n\nNo moon contracts are listed right now.\n\n",
                row + ": a list of only no-contract moons did not retain the empty-list message\n" + page.displayText);
        }

        private static void TestNoContractMoonIsOmittedAndSalvageListed()
        {
            const string row = "[1760-W14B-R6 NoContractMoonIsOmittedAndSalvageListed]";
            Terminal terminal = Scene();
            // Gordion carries the no-contract verdict with no assignment; Starlance carries the verdict
            // too but the host assigned it a contract, which always shows.
            MoonContractState.NoContractLevels.Add(_dawnNative);
            StartOfRound.Instance.levels = new[] { _company, _assurance, _dawnNative };
            MoonContractsTerminalCommand.Register(terminal);
            TerminalNode page = Owned(terminal).specialKeywordResult;
            MoonContractsTerminalCommand.Refresh(terminal, page);

            Assert(page.displayText == "\nCONTRACTS\n\n"
                + "Contract: Salvage \u2014 Assurance\n"
                + "Contract: Payload Haul \u2014 Starlance\n\n", row + "\n" + page.displayText);
            AssertNotContains(page.displayText, "Gordion", row + " the no-contract moon");
            AssertNotContains(page.displayText, "Contract: -", row + " a '-' contract line");
        }

        private static void TestRegistrationAndRender()
        {
            Terminal terminal = Scene();
            MoonContractsTerminalCommand.Register(terminal);

            TerminalKeyword keyword = Owned(terminal);
            Assert(keyword.word == MoonContractsTerminalCommand.Word && !keyword.isVerb,
                "The contract list was not registered as the 'contractlist' noun keyword.");
            Assert(terminal.terminalNodes.allKeywords.All(k => !string.Equals(k.word, MoonContractLguTerminalTakeover.Word, StringComparison.OrdinalIgnoreCase)),
                "A 'contracts' keyword was added; that word belongs to LGU's application.");
            TerminalNode page = keyword.specialKeywordResult;
            Assert(page != null && page.clearPreviousText, "The contractlist keyword has no page.");

            MoonContractsTerminalCommand.Refresh(terminal, page);
            string text = page.displayText;
            string[] lines = text.Split('\n');
            Assert(lines.Contains("Contract: Pest Control \u2014 Experimentation")
                && lines.Contains("Contract: Salvage \u2014 Assurance")
                && lines.Contains("Contract: Payload Haul \u2014 Starlance"),
                "Routable moons are missing their full contract line: " + text);
            Assert(text.IndexOf("Experimentation", StringComparison.Ordinal) < text.IndexOf("Assurance", StringComparison.Ordinal)
                && text.IndexOf("Assurance", StringComparison.Ordinal) < text.IndexOf("Starlance", StringComparison.Ordinal),
                "Rows are not in StartOfRound.levels order.");
            AssertNotContains(text, "Gordion", "Company level without a contract (no-contract verdict)");
            AssertNotContains(text, "Liquidation", "level without a route node");
            AssertNotContains(text, "Artifice", "DawnLib hidden vanilla moon");
            AssertNotContains(text, "Secret", "LLL hidden route (DawnLib predicate)");
            AssertNotContains(text, "Gated", "LLL locked route (LLL flag)");
            AssertNotContains(text, "Barred", "DawnLib locked route");
            AssertNotContains(text, "Scrubbed", "LLL custom moon the user unregistered");
            AssertNotContains(text, "Stray", "level DawnLib has not described (fail closed)");
            AssertNotContains(text, "[Pest", "short catalogue tag");
        }

        private static void TestLiveAssignmentRefresh()
        {
            Terminal terminal = Scene();
            MoonContractsTerminalCommand.Register(terminal);
            TerminalNode page = Owned(terminal).specialKeywordResult;

            MoonContractsTerminalCommand.Refresh(terminal, page);
            MoonContractState.Titles[_experimentation] = "Waste Disposal";
            MoonContractsTerminalCommand.Refresh(terminal, page);

            AssertContains(page.displayText, "Contract: Waste Disposal \u2014 Experimentation", "next orbit's assignment");
            AssertNotContains(page.displayText, "Pest Control", "previous orbit's assignment");
        }

        private static void TestSecondTerminalRebindsOneKeyword()
        {
            Terminal first = Scene();
            MoonContractsTerminalCommand.Register(first);
            // A reloaded scene brings a new Terminal over the same shared TerminalNodes.
            var second = new Terminal { terminalNodes = first.terminalNodes };
            MoonContractsTerminalCommand.Register(second);
            MoonContractsTerminalCommand.Register(second);

            Assert(second.terminalNodes.allKeywords.Count(k => k.name == MoonContractsTerminalCommand.KeywordName) == 1,
                "Repeated Terminal.Start duplicated the contractlist keyword.");
            TerminalNode page = Owned(second).specialKeywordResult;
            MoonContractsTerminalCommand.Refresh(second, page);
            AssertContains(page.displayText, "Experimentation", "rebound page renders on the new terminal");
        }

        private static void TestForeignKeywordKeepsWord()
        {
            Terminal terminal = Scene();
            MoonContractsTerminalCommand.Register(terminal);
            var foreignPage = new TerminalNode { displayText = "other mod" };
            var foreign = new TerminalKeyword { name = "contractlist_keyword", word = "contractlist", specialKeywordResult = foreignPage };
            terminal.terminalNodes.allKeywords = terminal.terminalNodes.allKeywords.Append(foreign).ToArray();
            int warnings = ContractsBootstrap.Log.Warnings.Count;

            MoonContractsTerminalCommand.Register(terminal);
            MoonContractsTerminalCommand.Register(terminal);

            Assert(ReferenceEquals(foreign.specialKeywordResult, foreignPage) && foreign.word == "contractlist",
                "The contract list overwrote another owner's keyword.");
            Assert(terminal.terminalNodes.allKeywords.All(k => k.name != MoonContractsTerminalCommand.KeywordName),
                "Our keyword stayed registered on a word another keyword now holds.");
            Assert(ContractsBootstrap.Log.Warnings.Count - warnings <= 1,
                "A keyword collision was reported more than once per session.");
            Assert(ReferenceEquals(LguTerminalFixture.Submit(terminal, "contractlist"), foreignPage),
                "Typing the other owner's word did not reach its page.");
        }

        private static void TestInteractiveApplicationKeepsWord()
        {
            Terminal terminal = Scene();
            MoonContractsTerminalCommand.Register(terminal);
            LguTerminalFixture.Register(MoonContractsTerminalCommand.Word, LguTerminalFixture.ForeignApplication);
            try
            {
                MoonContractsTerminalCommand.Register(terminal);
                Assert(terminal.terminalNodes.allKeywords.All(k => k.name != MoonContractsTerminalCommand.KeywordName),
                    "The contract list kept a word an Interactive Terminal API application now holds.");
                TerminalNode result = LguTerminalFixture.Submit(terminal, MoonContractsTerminalCommand.Word);
                Assert(ReferenceEquals(result, LguTerminalFixture.HelpNode) && LguTerminalFixture.Opened.Count == 1
                    && LguTerminalFixture.Opened[0].Application == LguTerminalFixture.ForeignApplicationName,
                    "The other application did not open for its word.");
            }
            finally
            {
                LguTerminalFixture.Unregister(MoonContractsTerminalCommand.Word);
            }

            MoonContractsTerminalCommand.Register(terminal);
            Assert(Owned(terminal).word == MoonContractsTerminalCommand.Word,
                "The contract list did not come back once its word was free again.");
        }

        private static void TestDuplicateNames()
        {
            Terminal terminal = Scene();
            MoonContractState.Titles[_echoA] = "Survey";
            MoonContractState.Titles[_echoB] = "Defuse";

            MoonContractsTerminalCommand.Register(terminal);
            TerminalNode page = Owned(terminal).specialKeywordResult;
            MoonContractsTerminalCommand.Refresh(terminal, page);

            AssertContains(page.displayText, "Contract: Survey \u2014 12 Echo", "first duplicate-name moon");
            AssertContains(page.displayText, "Contract: Defuse \u2014 90 Echo", "second duplicate-name moon");
        }

        private static void TestOtherNodesUntouched()
        {
            Terminal terminal = Scene();
            MoonContractsTerminalCommand.Register(terminal);
            var moons = terminal.terminalNodes.allKeywords.First(k => k.word == "moons").specialKeywordResult;
            MoonContractsTerminalCommand.Refresh(terminal, moons);
            Assert(moons.displayText == "MOONS", "The contracts refresh rewrote another node.");
        }

        /// <summary>'contracts' and 'contractlist' print the one page the keyword owns, filled
        /// by the LoadNewNode refresh, whichever word was typed.</summary>
        private static void TestTakeoverServesTheListPage()
        {
            Terminal terminal = Scene();
            MoonContractsTerminalCommand.Register(terminal);
            TerminalNode page = Owned(terminal).specialKeywordResult;

            LguTakeoverRows.Host(suppress: true);
            TerminalNode result = LguTerminalFixture.Submit(terminal, MoonContractLguTerminalTakeover.Word);
            Assert(ReferenceEquals(result, page), "'contracts' on a suppressing host did not print the contractlist page.");
            MoonContractsTerminalCommand.Refresh(terminal, result);
            AssertContains(result.displayText, "Contract: Pest Control \u2014 Experimentation", "list printed for 'contracts'");
            AssertContains(result.displayText, "Contract: Payload Haul \u2014 Starlance", "list printed for 'contracts'");

            foreach (bool suppress in new[] { true, false })
            {
                LguTakeoverRows.Host(suppress);
                Assert(ReferenceEquals(LguTerminalFixture.Submit(terminal, MoonContractsTerminalCommand.Word), page)
                    && LguTerminalFixture.Opened.Count == 0,
                    "'contractlist' did not print the list with suppression " + (suppress ? "on." : "off."));
            }
            LguTakeoverRows.Host(suppress: true);
        }

        private static void TestHelpTracksTakeover()
        {
            Terminal terminal = Scene();
            TerminalNode helpPage = AddHelpKeyword(terminal);
            MoonContractsTerminalCommand.Register(terminal);
            const string original = "Existing terminal help\n";

            LguTakeoverRows.Host(suppress: true);
            string text = Help(terminal, helpPage);
            Assert(text.StartsWith(original, StringComparison.Ordinal), "The command replaced existing HELP.");
            AssertContains(text, TakeoverHeading, "HELP on a suppressing host");
            AssertNotContains(text, ListHeading, "HELP on a suppressing host");
            string first = text;
            MoonContractsTerminalCommand.AddHelp(terminal, helpPage, ref text);
            Assert(text == first, "Repeated HELP processing duplicated the command.");
            string unrelated = original;
            MoonContractsTerminalCommand.AddHelp(terminal, new TerminalNode(), ref unrelated);
            Assert(unrelated == original, "HELP annotation changed a non-HELP page.");

            LguTakeoverRows.Host(suppress: false);
            text = Help(terminal, helpPage);
            AssertContains(text, ListHeading, "HELP on a host with suppression off");
            AssertNotContains(text, TakeoverHeading, "HELP on a host with suppression off");

            LguTakeoverRows.Session(server: false, suppress: false);
            text = Help(terminal, helpPage);
            AssertContains(text, TakeoverHeading, "HELP on a connected client whose own config is false");
            AssertNotContains(text, ListHeading, "HELP on a connected client whose own config is false");

            LguTakeoverRows.Session(server: true, suppress: false);
            text = Help(terminal, helpPage);
            AssertContains(text, ListHeading, "HELP on a host in a session with suppression off");

            LguTerminalFixture.Register(MoonContractsTerminalCommand.Word, LguTerminalFixture.ForeignApplication);
            try
            {
                MoonContractsTerminalCommand.Register(terminal);
                LguTakeoverRows.Host(suppress: false);
                Assert(Help(terminal, helpPage) == original, "HELP advertised a command when no word prints the list.");
                LguTakeoverRows.Host(suppress: true);
                text = Help(terminal, helpPage);
                AssertContains(text, TakeoverHeading, "HELP while 'contractlist' is taken but the takeover is live");
                AssertNotContains(text, ListHeading, "HELP while 'contractlist' is taken");
            }
            finally
            {
                LguTerminalFixture.Unregister(MoonContractsTerminalCommand.Word);
                MoonContractsTerminalCommand.Register(terminal);
            }
        }

        private static TerminalNode AddHelpKeyword(Terminal terminal)
        {
            var helpPage = new TerminalNode();
            terminal.terminalNodes.allKeywords = terminal.terminalNodes.allKeywords.Append(
                new TerminalKeyword { word = "help", specialKeywordResult = helpPage }).ToArray();
            return helpPage;
        }

        private static string Help(Terminal terminal, TerminalNode helpPage)
        {
            string text = "Existing terminal help\n";
            MoonContractsTerminalCommand.AddHelp(terminal, helpPage, ref text);
            return text;
        }

        /// <summary>
        /// One level per visibility source. DawnLib gives every level a DawnMoonInfo with the
        /// route node and purchase predicate; LLL gives its own levels an ExtendedLevel, and
        /// Dawn-native moons an External one with IsRouteRemoved set (LLL DawnLibCompatibility).
        /// </summary>
        private static Terminal Scene()
        {
            _experimentation = Level(0, "41 Experimentation", Success());
            _assurance = Level(1, "220 Assurance", Success());
            _company = Level(3, "71 Gordion", Success());
            _liquidation = new SelectableLevel { levelID = 4, PlanetName = "44 Liquidation",
                DawnInfo = new DawnMoonInfo { DawnPurchaseInfo = new DawnPurchaseInfo { PurchasePredicate = Success() } } };
            _artifice = Level(10, "68 Artifice", Hidden(isFailure: false));
            _lllHidden = Level(11, "Secret", Hidden(isFailure: false));
            _lllLocked = Level(12, "Gated", Success());
            _dawnLocked = Level(13, "Barred", new ConstantTerminalPredicate(new TerminalPurchaseResult.FailedPurchaseResult()));
            _lllRemoved = Level(14, "Scrubbed", Success());
            _dawnNative = Level(15, "Starlance", Success());
            _noDawnInfo = new SelectableLevel { levelID = 16, PlanetName = "Stray" };
            _echoA = Level(50, "12 Echo", Success());
            _echoB = Level(50, "90 Echo", Success());
            StartOfRound.Instance = new StartOfRound
            {
                levels = new[] { _experimentation, _assurance, _company, _liquidation, _artifice, _lllHidden, _lllLocked,
                    _dawnLocked, _lllRemoved, _dawnNative, _noDawnInfo, _echoA, _echoB },
            };

            MoonContractState.Titles.Clear();
            MoonContractState.Titles[_experimentation] = "Pest Control";
            MoonContractState.NoContractLevels.Clear();
            MoonContractState.NoContractLevels.Add(_company);
            MoonContractState.Titles[_dawnNative] = "Payload Haul";
            LevelManager.Levels.Clear();
            LevelManager.Levels[_lllHidden] = new ExtendedLevel { IsRouteHidden = true };
            LevelManager.Levels[_lllLocked] = new ExtendedLevel { IsRouteLocked = true };
            LevelManager.Levels[_lllRemoved] = new ExtendedLevel { IsRouteRemoved = true };
            LevelManager.Levels[_dawnNative] = new ExtendedLevel { IsRouteRemoved = true, ContentType = ContentType.External };
            LevelManager.Levels[_assurance] = new ExtendedLevel { ContentType = ContentType.Vanilla };

            var moons = new TerminalKeyword { name = "Moons", word = "moons", specialKeywordResult = new TerminalNode { displayText = "MOONS" } };
            return new Terminal { terminalNodes = new TerminalNodesList { allKeywords = new[] { moons } } };
        }

        private static SelectableLevel Level(int id, string name, ITerminalPurchasePredicate predicate) => new SelectableLevel
        {
            levelID = id,
            PlanetName = name,
            DawnInfo = new DawnMoonInfo
            {
                RouteNode = new TerminalNode { displayText = name + " route" },
                DawnPurchaseInfo = new DawnPurchaseInfo { PurchasePredicate = predicate },
            },
        };

        private static ITerminalPurchasePredicate Success()
            => new ConstantTerminalPredicate(new TerminalPurchaseResult.SuccessPurchaseResult());

        private static ITerminalPurchasePredicate Hidden(bool isFailure)
            => new ConstantTerminalPredicate(new TerminalPurchaseResult.HiddenPurchaseResult { IsFailure = isFailure });

        private static TerminalKeyword Owned(Terminal terminal)
        {
            TerminalKeyword keyword = terminal.terminalNodes.allKeywords
                .FirstOrDefault(k => k.name == MoonContractsTerminalCommand.KeywordName);
            Assert(keyword != null, "The contracts keyword is not registered.");
            return keyword;
        }

        private static void AssertContains(string source, string expected, string subject)
            => Assert(source.IndexOf(expected, StringComparison.Ordinal) >= 0, subject + " is missing: " + expected + "\n" + source);

        private static void AssertNotContains(string source, string forbidden, string subject)
            => Assert(source.IndexOf(forbidden, StringComparison.Ordinal) < 0, subject + " leaked: " + forbidden + "\n" + source);
    }
}
