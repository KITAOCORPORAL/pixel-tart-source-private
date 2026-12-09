using System.Runtime.InteropServices;
using System.Windows.Automation;
internal static partial class Driver
{
    [DllImport("user32")]static extern bool AttachThreadInput(uint a,uint b,bool attach);
    [DllImport("user32")]static extern nint SetFocus(nint h);
    [DllImport("user32")]static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")]static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32")]static extern bool SetKeyboardState(byte[] state);
    [DllImport("user32")]static extern uint MapVirtualKey(uint v,uint type);
    static void Shortcut(int key,bool ctrl=false)
    {
        var h=Windows().Single(w=>AutomationElement.FromHandle(w).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"SidebarSettingsButton"))!=null);
        var tid=GetWindowThreadProcessId(h,out var pid);if(pid!=app.Id || !AttachThreadInput(GetCurrentThreadId(),tid,true))throw new InvalidOperationException("private key queue");
        var before=new byte[256];
        try { SetForegroundWindow(h);SetFocus(h);if(!GetKeyboardState(before))throw new InvalidOperationException("key state");var state=(byte[])before.Clone();if(ctrl)state[0x11]=state[0xA2]=0x80;if(!SetKeyboardState(state))throw new InvalidOperationException("modifiers"); var flags=(MapVirtualKey((uint)key,0)<<16)|1u;PostMessage(h,0x100,key,(nint)flags);Thread.Sleep(180);PostMessage(h,0x101,key,unchecked((nint)(int)(flags|0xC0000000)));Thread.Sleep(120); }
        finally{SetKeyboardState(before);AttachThreadInput(GetCurrentThreadId(),tid,false);}
    }
}
