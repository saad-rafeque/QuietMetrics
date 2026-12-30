using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace QuietMetrics {
internal static class CollisionChecks {
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    internal static IEnumerable<string> Run(){
        var results=new List<string>();
        var horizontal=new Rectangle(0,100,1000,40);
        var occupied=new[]{new Rectangle(0,100,100,40),new Rectangle(250,100,100,40),new Rectangle(300,100,80,40),new Rectangle(800,100,250,40)};
        var gaps=CollisionGeometry.Gaps(horizontal,false,occupied,8);
        Require(gaps.SequenceEqual(new[]{new Rectangle(108,100,134,40),new Rectangle(388,100,404,40)}),"Overlapping app buttons and a foreign meter must be merged with clearance.");
        var grown=occupied.Concat(new[]{new Rectangle(340,100,220,40)}).ToArray();
        var later=CollisionGeometry.Gaps(horizontal,false,grown,8);
        Require(later.SequenceEqual(new[]{new Rectangle(108,100,134,40),new Rectangle(568,100,224,40)}),"Growing task buttons must consume the former free interval.");
        Require(!CollisionGeometry.Gaps(horizontal,false,new[]{horizontal},8).Any(),"A fully occupied taskbar must have no gap.");
        Require(!CollisionGeometry.Gaps(new Rectangle(0,0,10,40),false,new Rectangle[0],8).Any(),"Edge clearance must hide a too-narrow taskbar.");
        Require(CollisionGeometry.Gaps(horizontal,false,new[]{new Rectangle(200,10,100,40)},8).SequenceEqual(new[]{new Rectangle(8,100,984,40)}),"Off-taskbar windows must not consume space.");
        results.Add("PASS: taskbar obstacle merging, growing app buttons, full occupancy, edge clearance and off-bar windows");

        var foreign=new CollisionWindow{Process=20,Bounds=new Rectangle(600,100,140,40),Order=1};
        Require(CollisionGeometry.IsObstacle(horizontal,5,foreign,10),"An intersecting foreign window above the taskbar must be reserved.");
        foreign.Order=8;Require(!CollisionGeometry.IsObstacle(horizontal,5,foreign,10),"A window behind the taskbar must not consume space.");
        foreign.Topmost=true;Require(CollisionGeometry.IsObstacle(horizontal,5,foreign,10),"Foreign topmost overlays must be reserved regardless of transient order.");
        foreign.Process=10;Require(!CollisionGeometry.IsObstacle(horizontal,5,foreign,10),"QuietMetrics must not collide with its own strip.");
        foreign.Process=20;foreign.Shell=true;Require(!CollisionGeometry.IsObstacle(horizontal,5,foreign,10),"Desktop and taskbar containers must be excluded.");
        foreign.Shell=false;foreign.Bounds=new Rectangle(600,20,140,40);Require(!CollisionGeometry.IsObstacle(horizontal,5,foreign,10),"A nonintersecting overlay must be ignored.");
        Require(CollisionGeometry.IsLayoutEvent(0x800b)&&CollisionGeometry.IsLayoutEvent(0x8004)&&!CollisionGeometry.IsLayoutEvent(0x800c),"Location/reorder events must invalidate geometry without invalidating on changing meter text.");
        results.Add("PASS: foreign overlay filtering, own-window exclusion and layout event selection");

        var child=new CollisionWindow{Handle=new IntPtr(88),Process=20,Class="#32770",Bounds=new Rectangle(1285,1030,106,40)};
        Require(CollisionGeometry.IsEmbeddedObstacle(child,10),"A TrafficMonitor-style embedded dialog must be reserved even without topmost style or a top-level handle.");
        child.Process=10;Require(!CollisionGeometry.IsEmbeddedObstacle(child,10),"Our own embedded windows must remain excluded.");
        child.Process=20;child.Class="Windows.UI.Composition.DesktopWindowContentBridge";
        Require(!CollisionGeometry.IsEmbeddedObstacle(child,10),"A shell composition container is not fully occupied.");
        child.Class="CustomDeskBand";Require(CollisionGeometry.IsEmbeddedObstacle(child,10),"Custom desk bands must be protected even when hosted by Explorer itself.");
        var shell=new CollisionWindow{Handle=new IntPtr(1),Order=0};var strip=new CollisionWindow{Handle=new IntPtr(2),Order=1};
        Require(CollisionGeometry.IsAbove(shell.Handle,strip.Handle,new[]{shell,strip}),"Explorer above an existing strip must request a z-order repair.");
        Require(!CollisionGeometry.IsAbove(strip.Handle,shell.Handle,new[]{shell,strip}),"A correctly ordered strip must not be raised repeatedly.");
        Require(!CollisionGeometry.IsAbove(shell.Handle,new IntPtr(3),new[]{shell,strip}),"A not-yet-shown strip is raised by Show, not the repair path.");
        var taskbar=new Rectangle(0,1020,1920,60);var meterRect=new Rectangle(1285,1030,106,40);
        var safe=CollisionGeometry.Gaps(taskbar,false,new[]{new Rectangle(0,1020,569,60),meterRect,new Rectangle(1389,1020,531,60)},10);
        Require(!safe.Any(x=>x.Contains(new Rectangle(1211,1025,157,49))),"The screenshot's former overlapping position must no longer be admissible.");
        Require(safe.Any(x=>x.Contains(new Rectangle(1118,1025,157,49))),"The strip must retain a free position immediately left of the foreign meter.");
        results.Add("PASS: embedded third-party meter, custom desk band, shell container, screenshot placement and conditional z-order repair");

        var monitor=new Rectangle(0,0,1920,1080);var bottomBar=new Rectangle(0,1040,1920,40);
        var foreground=new IntPtr(101);
        var fullscreen=new CollisionWindow{Handle=foreground,Process=20,Bounds=monitor,Order=1};
        Require(CollisionGeometry.IsObstacle(bottomBar,5,fullscreen,10,false,foreground,monitor),"Fullscreen windows remain obstacles by default.");
        Require(!CollisionGeometry.IsObstacle(bottomBar,5,fullscreen,10,true,foreground,monitor),"The explicit fullscreen setting must allow the foreground fullscreen window.");
        var otherFullscreen=new CollisionWindow{Handle=new IntPtr(102),Process=21,Bounds=monitor,Topmost=true};
        Require(CollisionGeometry.IsObstacle(bottomBar,5,otherFullscreen,10,true,foreground,monitor),"The fullscreen setting must not exempt other full-screen windows.");
        var meter=new CollisionWindow{Handle=new IntPtr(103),Process=22,Bounds=new Rectangle(1400,1040,150,40),Topmost=true};
        Require(CollisionGeometry.IsObstacle(bottomBar,5,meter,10,true,foreground,monitor),"A separate meter must remain reserved above a fullscreen app.");
        Require(CollisionGeometry.IsObstacle(bottomBar,5,meter,10,true,meter.Handle,monitor),"Foreground status alone must not exempt a taskbar overlay.");
        var retained=new[]{fullscreen,meter}.Where(x=>CollisionGeometry.IsObstacle(bottomBar,5,x,10,true,foreground,monitor)).Select(x=>x.Bounds).Concat(new[]{new Rectangle(0,1040,400,40),new Rectangle(1700,1040,220,40)}).ToArray();
        var allowedGaps=CollisionGeometry.Gaps(bottomBar,false,retained,8);
        Require(allowedGaps.Any()&&!allowedGaps.Any(x=>retained.Any(y=>CollisionGeometry.Intersects(x,y))),"Fullscreen permission must preserve buttons, notifications and separate overlay obstacles.");
        var leftMonitor=new Rectangle(-1920,0,1920,1080);fullscreen.Bounds=leftMonitor;
        Require(CollisionGeometry.IsForegroundFullscreen(fullscreen,foreground,leftMonitor)&&!CollisionGeometry.IsForegroundFullscreen(fullscreen,foreground,monitor),"Fullscreen coverage must use the relevant monitor, including negative coordinates.");
        fullscreen.Bounds=new Rectangle(-1920,0,3840,1080);
        Require(CollisionGeometry.IsForegroundFullscreen(fullscreen,foreground,leftMonitor)&&CollisionGeometry.IsForegroundFullscreen(fullscreen,foreground,monitor),"A spanning fullscreen window must cover each complete monitor.");
        fullscreen.Bounds=new Rectangle(-1920,1,1920,1079);
        Require(!CollisionGeometry.IsForegroundFullscreen(fullscreen,foreground,leftMonitor)&&!CollisionGeometry.IsForegroundFullscreen(fullscreen,IntPtr.Zero,leftMonitor),"Partial monitor coverage or missing foreground identity must not count as fullscreen.");
        Require(!new CollisionScene().SameGeometry(new CollisionScene{AllowFullscreen=true}),"A fullscreen-policy change must invalidate scene geometry.");
        Require(CollisionGeometry.IsShellSurface("StartMenuExperienceHost","Windows.UI.Core.CoreWindow")&&CollisionGeometry.IsShellSurface("explorer","XamlExplorerHostIslandWindow")&&!CollisionGeometry.IsShellSurface("explorer","CabinetWClass")&&!CollisionGeometry.IsShellSurface("game","Windows.UI.Core.CoreWindow"),"The Start menu must not count as a fullscreen app; file windows and games must.");
        results.Add("PASS: explicit fullscreen preference, foreground-only exemption, retained overlays and per-monitor coverage");

        var fresh=new TaskbarSpace{Stamp=1000};
        Require(fresh.FreshAt(1000)&&fresh.FreshAt(3500)&&!fresh.FreshAt(3501)&&!fresh.FreshAt(999),"Geometry freshness must expire and reject backward time.");
        fresh.Invalidated=true;Require(!fresh.FreshAt(1001),"A layout event must invalidate otherwise fresh geometry.");
        Require(!new TaskbarSpace().FreshAt(1000),"Unscanned taskbar geometry must never be usable.");
        var first=new CollisionBar{Handle=new IntPtr(1),Bounds=horizontal,Scale=1,Screen="test",Tray=new Rectangle(900,100,100,40)};
        var second=new CollisionBar{Handle=new IntPtr(1),Bounds=horizontal,Scale=1,Screen="test",Tray=new Rectangle(900,100,100,40)};
        Require(first.SameGeometry(second),"Equal scene geometry must avoid needless invalidation.");
        second.Tray=new Rectangle(850,100,150,40);Require(!first.SameGeometry(second),"A growing notification tray must invalidate geometry.");
        second.Tray=first.Tray;second.Obstacles.Add(new Rectangle(500,100,100,40));Require(!first.SameGeometry(second),"A newly appearing overlay must invalidate geometry.");
        second.Obstacles.Clear();second.Bounds.Offset(0,-5);Require(!first.SameGeometry(second),"Auto-hide taskbar motion must invalidate geometry.");
        second.Bounds=first.Bounds;first.Children.Add(new CollisionWindow{Handle=new IntPtr(9),Bounds=new Rectangle(100,100,200,40),Process=20,Class="ReBarWindow32"});
        second.Children.Add(new CollisionWindow{Handle=new IntPtr(9),Bounds=new Rectangle(100,100,200,40),Process=20,Class="ReBarWindow32"});
        Require(first.SameGeometry(second),"Identical native child layout must remain valid.");
        second.Children[0].Bounds=new Rectangle(100,100,300,40);Require(!first.SameGeometry(second),"A shell button container resize must refresh accessibility geometry even when the container is not occupied itself.");
        results.Add("PASS: bounded geometry freshness, invalidation, notification growth and auto-hide motion");

        // Compare against a separate pixel occupancy oracle, including negative-coordinate monitors.
        var random=new Random(18473);
        for(int trial=0;trial<2000;trial++){
            bool vertical=(trial&1)!=0;int length=random.Next(1,350),thickness=random.Next(1,60),padding=random.Next(0,30);
            int left=random.Next(-1200,1200),top=random.Next(-900,900);
            var bounds=new Rectangle(left,top,vertical?thickness:length,vertical?length:thickness);
            var obstacles=new List<Rectangle>();int count=random.Next(0,25);
            for(int i=0;i<count;i++)obstacles.Add(new Rectangle(left+random.Next(-80,bounds.Width+80),top+random.Next(-80,bounds.Height+80),random.Next(0,180),random.Next(0,100)));
            var actual=CollisionGeometry.Gaps(bounds,vertical,obstacles,padding);int start=vertical?bounds.Top:bounds.Left;
            for(int i=0;i<actual.Count;i++){
                var gap=actual[i];Require(bounds.Contains(gap)&&gap.Width>0&&gap.Height>0,"Every randomized gap must stay inside the taskbar.");
                if(i>0)Require((vertical?actual[i-1].Bottom:actual[i-1].Right)<=(vertical?gap.Top:gap.Left),"Randomized gaps must be ordered and disjoint.");
            }
            for(int position=0;position<length;position++){
                bool blocked=position<padding||position>=length-padding;
                foreach(var obstacle in obstacles){
                    var hit=Rectangle.Intersect(bounds,obstacle);if(hit.Width<=0||hit.Height<=0)continue;
                    int a=(vertical?hit.Top:hit.Left)-start,b=(vertical?hit.Bottom:hit.Right)-start;
                    if(position>=a-padding&&position<b+padding)blocked=true;
                }
                int coordinate=start+position;
                bool free=actual.Any(g=>coordinate>=(vertical?g.Top:g.Left)&&coordinate<(vertical?g.Bottom:g.Right));
                Require(free!=blocked,"Randomized subtraction disagreed with the independent occupancy oracle.");
            }
        }
        results.Add("PASS: 2,000 seeded horizontal/vertical gap cases against an independent pixel occupancy oracle");
        return results;
    }
}
}
