// The editor cannot add components whose script lives in the game's Assembly-CSharp.dll plugin; production
// AddComponent<ScanNodeProperties>() calls are redirected to this no-override subclass.
public class FixtureScanNode : ScanNodeProperties {}
