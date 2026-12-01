using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using MediaHub.Desktop;
internal static partial class Program {
    static void BrowserKey(ShellWindow w,Key key,RawInputModifiers modifiers=RawInputModifiers.None){w.KeyPress(key,modifiers,PhysicalKey.None,null);w.KeyRelease(key,modifiers,PhysicalKey.None,null);Flush();}
    static void RunBrowserChecks(ShellWindow w){
        w.Preview("media.video:sites.browser");Flush();
        Check("browser_viewport_fills_workspace_without_document_scroll_or_search_header",()=>{
            foreach(var size in new[]{(320,740),(375,812),(812,375),(1440,980)})foreach(var scale in new[]{1d,2d})foreach(var dark in new[]{false,true}){
                w.Width=size.Item1;w.Height=size.Item2;w.Present(scale,dark);Flush();var browser=Controls<BrowserWorkspace>(w).Single();
                Assert(!browser.GetVisualAncestors().Any(c=>c is ScrollViewer));Assert(browser.Bounds.Height>w.ClientSize.Height-65);Assert(browser.Viewport.Bounds.Height>w.ClientSize.Height-190);
                Assert(Math.Abs(browser.Viewport.Bounds.Width-browser.Bounds.Width)<1);Assert(!Controls<TextBox>(w).Any(c=>AutomationProperties.GetName(c)=="Поиск в разделе"));
                Assert(FindButton(w,"Новая вкладка").IsEnabled&&Controls<TextBox>(w).Any(c=>AutomationProperties.GetName(c)=="Адрес страницы"));
            }
        });
        w.Width=1440;w.Height=980;w.Present(1,true);Flush();
        Check("browser_tabs_address_shortcuts_and_session_survive_shell_rebuilds",()=>{
            var browser=Controls<BrowserWorkspace>(w).Single();int before=browser.TabCount;Click(w,"Новая вкладка");Assert(browser.TabCount==before+1);
            BrowserKey(w,Key.L,RawInputModifiers.Control);Assert(w.FocusManager!.GetFocusedElement() is TextBox address&&AutomationProperties.GetName(address)=="Адрес страницы");
            var input=Controls<TextBox>(w).Single(c=>AutomationProperties.GetName(c)=="Адрес страницы");input.Text="https://example.org/session";FindButton(w,"Обновить страницу").Focus();Flush();Assert(input.Text=="https://example.org/session");input.Focus();BrowserKey(w,Key.Enter);Assert(browser.CurrentAddress=="https://example.org/session");
            w.Width=1024;w.Present(1,false);Flush();Assert(ReferenceEquals(Controls<BrowserWorkspace>(w).Single(),browser)&&browser.CurrentAddress=="https://example.org/session");
            w.Preview("media.video:library.home");Flush();Assert(!Controls<BrowserWorkspace>(w).Any());w.Preview("media.video:sites.browser");Flush();Assert(ReferenceEquals(Controls<BrowserWorkspace>(w).Single(),browser)&&browser.TabCount==before+1&&browser.CurrentAddress=="https://example.org/session");
            Click(w,"Меню браузера");Assert(w.HasOverlay);Click(w,"Закрыть");BrowserKey(w,Key.W,RawInputModifiers.Control);Assert(browser.TabCount==before);
        });
        Check("browser_tab_budget_is_bounded_and_last_close_keeps_an_empty_tab",()=>{
            var browser=Controls<BrowserWorkspace>(w).Single();for(int i=0;i<15;i++)browser.NewTab(false);Flush();Assert(browser.TabCount==12);Assert(Has(w,"Открыто 12 вкладок. Закройте ненужную вкладку, чтобы добавить новую."));
            for(int i=0;i<12;i++)BrowserKey(w,Key.W,RawInputModifiers.Control);Assert(browser.TabCount==1&&browser.CurrentAddress=="");
        });
        w.Width=1440;w.Height=980;w.Present(1,true);w.Preview("media.video:library.home");Flush();
    }
}
