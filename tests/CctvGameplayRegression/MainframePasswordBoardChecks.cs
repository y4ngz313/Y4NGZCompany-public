using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Mainframe;
using static Checks;

// #1741 rows E: the linked MainframePasswordBoard over the embedded production word list. Every
// peer rebuilds the host's board from the seed in ActionBegan, so the board is a pure function of
// (seed, difficulty).
internal static class MainframePasswordBoardChecks
{
    private static readonly int[] Seeds = { 1, 2, 99, 12345 };
    private static readonly MainframeActionDifficulty[] Difficulties =
        { MainframeActionDifficulty.Easy, MainframeActionDifficulty.Medium, MainframeActionDifficulty.Hard };

    internal static void Run()
    {
        CheckDeterminism();
        CheckShape();
        CheckLikeness();
    }

    private static void CheckDeterminism()
    {
        foreach (MainframeActionDifficulty difficulty in Difficulties)
        {
            foreach (int seed in Seeds)
            {
                string first = Describe(MainframePasswordBoard.Generate(seed, difficulty));
                string second = Describe(MainframePasswordBoard.Generate(seed, difficulty));
                Check(first == second, $"E1 Generate({seed}, {difficulty}) must repeat:\n{first}\n---\n{second}");
            }

            string one = Describe(MainframePasswordBoard.Generate(1, difficulty));
            string two = Describe(MainframePasswordBoard.Generate(2, difficulty));
            Check(one != two, $"E1 seeds 1 and 2 must give different {difficulty} boards:\n{one}");
        }
        Pass("E1", "boards repeat per (seed, difficulty); seeds 1 and 2 differ");
    }

    private static void CheckShape()
    {
        foreach (MainframeActionDifficulty difficulty in Difficulties)
        {
            foreach (int seed in Seeds)
            {
                MainframePasswordBoard board = MainframePasswordBoard.Generate(seed, difficulty);
                string where = $"seed={seed} difficulty={difficulty}";
                int expectedCount = difficulty == MainframeActionDifficulty.Easy ? 8
                    : difficulty == MainframeActionDifficulty.Medium ? 10 : 12;
                bool lengthOk = difficulty == MainframeActionDifficulty.Easy ? board.WordLength == 5
                    : difficulty == MainframeActionDifficulty.Medium ? board.WordLength == 6
                    : board.WordLength == 7 || board.WordLength == 8;
                Check(lengthOk, $"E2 word length {board.WordLength} is wrong for {where}.");
                Check(board.Words.Count == expectedCount && board.WordSpans.Count == expectedCount,
                    $"E2 {where} must have {expectedCount} words and spans: words={board.Words.Count} spans={board.WordSpans.Count}.");

                const int rowCount = MainframePasswordBoard.ColumnCount * MainframePasswordBoard.RowsPerColumn;
                Check(rowCount == 34 && board.Rows.Count == rowCount && board.RowAddresses.Count == rowCount,
                    $"E2 {where} must have 34 rows and addresses: rows={board.Rows.Count} addresses={board.RowAddresses.Count}.");
                foreach (string row in board.Rows)
                    Check(row.Length == MainframePasswordBoard.RowWidth && MainframePasswordBoard.RowWidth == 12,
                        $"E2 {where} row '{row}' must be 12 characters.");

                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string word in board.Words)
                    Check(word.Length == board.WordLength && seen.Add(word),
                        $"E2 {where} word '{word}' must be {board.WordLength} letters and appear once.");
                Check(seen.Contains(board.Answer), $"E2 {where} answer '{board.Answer}' must be one of the words.");

                foreach (MainframeWordSpan span in board.WordSpans)
                {
                    string word = board.Words[span.WordIndex];
                    string printed = board.Rows[span.Row].Substring(span.Column, board.WordLength);
                    Check(printed == word,
                        $"E2 {where} word {span.WordIndex} '{word}' must print at row {span.Row} column {span.Column}: found '{printed}'.");
                }
            }
        }
        Pass("E2", "word lengths 5/6/7-8, counts 8/10/12, 34x12 rows, each word at its span");
    }

    private static void CheckLikeness()
    {
        (string guess, string answer, int expected)[] cases =
            { ("VALVE", "VAULT", 2), ("ABCDE", "ABCDE", 5), ("abcde", "ABCDE", 5), (null, "X", 0) };
        foreach ((string guess, string answer, int expected) in cases)
        {
            int likeness = MainframePasswordBoard.Likeness(guess, answer);
            Check(likeness == expected, $"E3 Likeness('{guess}', '{answer}') must be {expected}: actual={likeness}.");
        }
        Pass("E3", "likeness counts same-position letters, case-insensitive, null is 0");
    }

    private static string Describe(MainframePasswordBoard board)
    {
        var text = new System.Text.StringBuilder();
        text.Append("len=").Append(board.WordLength).Append(" answer=").Append(board.Answer);
        text.Append(" words=").Append(string.Join(",", board.Words));
        text.Append(" spans=");
        foreach (MainframeWordSpan span in board.WordSpans)
            text.Append(span.WordIndex).Append('@').Append(span.Row).Append(':').Append(span.Column).Append(' ');
        text.Append(" brackets=");
        foreach (BracketPair pair in board.Brackets)
            text.Append(pair.Row).Append(':').Append(pair.Start).Append('-').Append(pair.End)
                .Append('/').Append(pair.Effect).Append('/').Append(pair.DudIndex).Append(' ');
        text.Append(" addresses=").Append(string.Join(",", board.RowAddresses));
        text.Append(" rows=").Append(string.Join("|", board.Rows));
        return text.ToString();
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
