// 조사용: Skydive 프로세스에서 나오는 UI 자동화 이벤트를 N초 동안 기록한다.
// 사용: EventProbe.exe <결과 파일> <초>
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Interop.UIAutomationClient;

static class P
{
    static StreamWriter log;
    static int[] pids;
    static readonly Stopwatch sw = Stopwatch.StartNew();

    public static void Log(string s)
    {
        lock (sw) { log.WriteLine($"+{sw.Elapsed.TotalSeconds:F1} {s}"); log.Flush(); }
    }

    public static string Desc(IUIAutomationElement e)
    {
        try
        {
            if (e == null) return "(null)";
            return $"pid={e.CurrentProcessId} type={e.CurrentControlType} name=\"{e.CurrentName}\" id=\"{e.CurrentAutomationId}\" class=\"{e.CurrentClassName}\"";
        }
        catch (Exception ex) { return "(읽기 실패 " + ex.Message + ")"; }
    }

    public static bool Ours(IUIAutomationElement e)
    {
        try { return e != null && pids.Contains(e.CurrentProcessId); } catch { return false; }
    }

    static int Main(string[] args)
    {
        string outFile = args.Length > 0 ? args[0] : "events.txt";
        int secs = args.Length > 1 ? int.Parse(args[1]) : 40;
        log = new StreamWriter(outFile, false, new UTF8Encoding(false));
        pids = Process.GetProcessesByName("Skydive").Select(p => p.Id).ToArray();
        Log("Skydive pid: " + string.Join(",", pids));
        var t = new Thread(() =>
        {
            try
            {
                var uia = new CUIAutomation8();
                var root = uia.GetRootElement();
                var h = new H();
                ((IUIAutomation5)uia).AddNotificationEventHandler(root, TreeScope.TreeScope_Subtree, null, h);
                int[] evs = { 20024 /*LiveRegionChanged*/, 20015 /*Text_TextChanged*/, 20016 /*WindowOpened*/, 20006 /*AsyncContentLoaded*/, 20023 /*SystemAlert*/ };
                foreach (var ev in evs) uia.AddAutomationEventHandler(ev, root, TreeScope.TreeScope_Subtree, null, h);
                uia.AddPropertyChangedEventHandler(root, TreeScope.TreeScope_Subtree, null, h,
                    new[] { 30005 /*Name*/, 30045 /*ValueValue*/, 30159 /*FullDescription*/, 30013 /*HelpText*/, 30094 /*ItemStatus*/ });
                uia.AddStructureChangedEventHandler(root, TreeScope.TreeScope_Subtree, null, h);
                Log("이벤트 등록 끝");
                Thread.Sleep(secs * 1000);
                uia.RemoveAllEventHandlers();
            }
            catch (Exception ex) { Log("실패: " + ex); }
        });
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
        t.Join();
        Log("--- 끝 ---");
        log.Close();
        return 0;
    }
}

class H : IUIAutomationNotificationEventHandler, IUIAutomationEventHandler, IUIAutomationPropertyChangedEventHandler, IUIAutomationStructureChangedEventHandler
{
    public void HandleNotificationEvent(IUIAutomationElement sender, NotificationKind kind, NotificationProcessing proc, string displayString, string activityId)
    {
        if (!P.Ours(sender)) return;
        P.Log($"NOTIFICATION kind={kind} proc={proc} activity=\"{activityId}\" text=\"{displayString}\" from {P.Desc(sender)}");
    }

    public void HandleAutomationEvent(IUIAutomationElement sender, int eventId)
    {
        if (!P.Ours(sender)) return;
        P.Log($"EVENT {eventId} from {P.Desc(sender)}");
    }

    public void HandlePropertyChangedEvent(IUIAutomationElement sender, int propertyId, object newValue)
    {
        if (!P.Ours(sender)) return;
        P.Log($"PROP {propertyId} = \"{newValue}\" from {P.Desc(sender)}");
    }

    public void HandleStructureChangedEvent(IUIAutomationElement sender, StructureChangeType changeType, int[] runtimeId)
    {
        if (!P.Ours(sender)) return;
        P.Log($"STRUCT {changeType} from {P.Desc(sender)}");
    }
}
