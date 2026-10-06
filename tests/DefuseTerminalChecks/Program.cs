using Y4NGZCompany.Contracts.Defuse;

int passed = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); passed++; }
var session = new DefuseTerminalSession();
bool owned = false;
int submissions = 0;
string marking = null, display = null;
string[] wires = null;
string response = "DIAGNOSTIC SAVED";
bool Send(string input, out string text)
{
    bool handled = session.TryHandle(input, owned, () => "STATUS RESULT", () => "MANUAL RESULT",
        () => "REPORT CODE 1234", (m, d, w) => { submissions++; marking = m; display = d; wires = w; return response; }, out text);
    owned = handled;
    return handled;
}
string Enter(string input) { Check(Send(input, out var text), "Not handled: " + input); return text; }
Check(!Send("confirm", out _), "Captured a vanilla confirmation");
Check(!Send("3", out _), "Captured a number outside Field Support");
foreach (var alias in new[] { "DEFUSE", "fieldsupport", "field support" })
    Check(Enter(alias).Contains("FIELD SUPPORT"), "Alias failed");
Check(Enter("defuse status") == "STATUS RESULT", "Status inaccessible");
Check(Enter("defuse instructions") == "MANUAL RESULT", "Manual inaccessible");
Check(Enter("defuse report") == "REPORT CODE 1234", "Report inaccessible");
foreach (int count in new[] { 3, 4, 5 })
{
    Enter("defuse start");
    Check(Enter("99").Contains("not one of the choices"), "Invalid marking accepted");
    Enter("5"); // TYPE-7
    Enter("LOCKED");
    Check(Enter("2").Contains("not one of the choices"), "Invalid total accepted");
    Enter(count.ToString());
    Check(Enter("submit").Contains("Complete the observations"), "Early submit allowed");
    int before = submissions;
    for (int i = 0; i < count; i++) Enter(i % 2 == 0 ? "RED" : "2");
    Check(submissions == before, "Form submitted without review");
    Check(Enter("submit") == "REPORT CODE 1234", "Successful diagnostic did not show report");
    Check(submissions == before + 1 && marking == "TYPE-7" && display == "LOCKED", "Observation fields corrupted");
    Check(wires.Length == count && wires[0] == "RED" && wires[1] == "BLUE", "Wire order corrupted");
}
Enter("defuse start"); Enter("KILO"); Enter("ARMED"); Enter("3"); Enter("RED"); Enter("BLUE"); Enter("GREEN");
Check(Enter("back").Contains("Wire 3 of 3"), "Back did not edit the last wire");
Enter("BLACK");
response = "FIELD SUPPORT UNAVAILABLE";
Check(Enter("submit") == response, "Backend failure hidden");
Check(Enter("back").Contains("Wire 3 of 3"), "Failed submission lost observations");
Enter("WHITE");
response = "DIAGNOSTIC SAVED";
Enter("submit");
Check(string.Join(",", wires) == "RED,BLUE,WHITE", "Correction did not reach backend");
Enter("defuse start"); Enter("KILO"); Enter("back");
Check(Enter("MANTA").Contains("display"), "Back did not revisit marking");
Check(!Send("moons", out _), "Captured vanilla moons command during form");
Check(!Send("1", out _), "Native navigation did not release form ownership");
Check(Enter("defuse").Contains("FIELD SUPPORT"), "Cannot reopen after native command");
Enter("start"); Enter("cancel");
Check(Enter("submit").Contains("Complete"), "Cancelled form remained submittable");
Check(DefusePlacementPolicy.IsSeparated(float.PositiveInfinity), "Empty registry rejected");
Check(!DefusePlacementPolicy.IsSeparated(0), "Co-located fixture accepted");
Check(!DefusePlacementPolicy.IsSeparated(.83f), "Reported mainframe-adjacent position accepted");
Check(!DefusePlacementPolicy.IsSeparated(24.99f) && DefusePlacementPolicy.IsSeparated(25f), "25m boundary incorrect");
Check(!DefusePlacementPolicy.IsSeparated(float.NaN), "Unknown distance accepted");
Console.WriteLine($"Defuse terminal and spacing checks passed: {passed}.");
