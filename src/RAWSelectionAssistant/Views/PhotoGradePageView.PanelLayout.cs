using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using RAWSelectionAssistant.Core.Services.Projects;

namespace RAWSelectionAssistant.Views;

public partial class PhotoGradePageView
{
 private bool restoringPanelLayout,savingPanelLayout;
 private double panelWidth=304;
 private readonly Dictionary<string,string[]> defaultSectionOrder=new();
 private readonly Dictionary<string,bool> defaultSectionExpanded=new();
 private ScrollViewer[] PanelPanes()=>[AdjustmentScroll,PaperScroll,LayersScroll,StylesScroll,VariantsScroll];
 private StackPanel? CurrentPanelGroup()=>PanelPanes()[Math.Clamp(EditModes.SelectedIndex,0,4)].Content as StackPanel;
 private void InitializePanelLayout()
 {
  foreach(var pane in PanelPanes())if(pane.Content is StackPanel group)
  {
   var sections=group.Children.OfType<Expander>().ToArray();
   defaultSectionOrder[pane.Name]=sections.Select(s=>(string)s.Tag).ToArray();
   foreach(var section in sections)defaultSectionExpanded[(string)section.Tag]=section.IsExpanded;
  }
 }
 private void SetPanelOpen(bool open)
 {
  // ActualWidth is still from the preceding arrange when the tab changes. A 40 DIP
  // collapsed rail or overlay must never replace the user's docked width.
  RememberDockedWidth();
  RightPanel.Visibility=open?Visibility.Visible:Visibility.Collapsed;
  PanelSplitter.Visibility=open?Visibility.Visible:Visibility.Collapsed;
  PanelColumn.MinWidth=open?280:0;PanelColumn.Width=new GridLength(open?panelWidth:0);SplitterColumn.Width=new GridLength(open?4:0);
 }
 private void RememberDockedWidth()
 {
  var requested=PanelColumn.Width;
  if(requested.IsAbsolute && requested.Value>=280)panelWidth=Math.Clamp(requested.Value,280,460);
 }
 private void PanelWidthChanged(object sender,DragCompletedEventArgs e)
 {
  panelWidth=Math.Clamp(PanelColumn.ActualWidth,280,460);PanelColumn.Width=new GridLength(panelWidth);SavePanelLayout();
 }
 private void SavePanelLayout()
 {
  // Before the first arrange R53 uses a provisional compact width. Expander events
  // during that pass must not become a saved request to hide the wide inspector.
  if(restoringPanelLayout||applyingParameterHierarchy||ActualWidth<=0||model is null||EditModes is null||defaultSectionOrder.Count==0)return;
  RememberDockedWidth();
  var sections=PanelPanes().SelectMany(p=>(p.Content as StackPanel)?.Children.OfType<Expander>()??[]).ToArray();
  var layout=new DarkroomPanelLayout(panelWidth,RightPanel.Visibility==Visibility.Visible,EditModes.SelectedIndex,solo,
   sections.Select(s=>(string)s.Tag).ToArray(),sections.Where(s=>!s.IsExpanded).Select(s=>(string)s.Tag).ToArray());
  savingPanelLayout=true;try{model.Layout=model.Layout with{Darkroom=layout};}finally{savingPanelLayout=false;}
 }
 private void RestorePanelLayout()
 {
  if(restoringPanelLayout||EditModes is null||defaultSectionOrder.Count==0)return;
  restoringPanelLayout=true;try
  {
   var layout=(model?.Layout.Darkroom??new DarkroomPanelLayout()).Normalize();
   solo=layout.Solo;
   // Reset the visibility before applying the stored width: a prior document must not leak its size.
   RightPanel.Visibility=Visibility.Collapsed;panelWidth=layout.Width;PanelColumn.Width=new GridLength(panelWidth);
   if(model?.Layout.Darkroom is null)
   {
    r53CompactPanelOpen=false;
    r53WidePanelOpen=true;
   }
   else
   {
    if(IsR53Compact(R53PageWidth-R53RailWidth))r53CompactPanelOpen=layout.Open;
    else r53WidePanelOpen=layout.Open;
   }
   SetPanelOpen(layout.Open);EditModes.SelectedIndex=layout.Tab;
   foreach(var pane in PanelPanes())if(pane.Content is StackPanel group)
   {
    var sections=group.Children.OfType<Expander>().ToArray();var order=layout.SectionOrder??defaultSectionOrder[pane.Name];
    var ordered=order.Select(id=>sections.FirstOrDefault(s=>Equals(s.Tag,id))).OfType<Expander>().Distinct().Concat(sections).Distinct().ToArray();
    if(!sections.SequenceEqual(ordered))PlaceSections(group,ordered);
    var expanded=false;foreach(var section in ordered)
    {
     var id=(string)section.Tag;var open=layout.CollapsedSections is null?defaultSectionExpanded[id]:!layout.CollapsedSections.Contains(id,StringComparer.Ordinal);
     section.IsExpanded=open&&(!solo||!expanded);expanded|=section.IsExpanded;
    }
   }
  }finally{restoringPanelLayout=false;}
 }
 private void SetSolo(bool enabled)
 {
  restoringPanelLayout=true;try
  {
   solo=enabled;if(solo)foreach(var pane in PanelPanes())if(pane.Content is StackPanel group)
   {var expanded=false;foreach(var section in group.Children.OfType<Expander>())if(section.IsExpanded){section.IsExpanded=!expanded;expanded=true;}}
  }finally{restoringPanelLayout=false;}
  SavePanelLayout();
 }
 private void SetSectionsExpanded(bool expanded)
 {
  restoringPanelLayout=true;try
  {
   // Explicitly expanding everything exits Solo instead of silently leaving just the final section open.
   if(expanded)solo=false;foreach(var section in CurrentPanelGroup()?.Children.OfType<Expander>()??[])section.IsExpanded=expanded;
  }finally{restoringPanelLayout=false;}
  SavePanelLayout();
 }
 private void MoveSection(Expander section,int direction)
 {
  if(section.Parent is not StackPanel group)return;
  var ordered=group.Children.OfType<Expander>().ToArray();
  int old=Array.IndexOf(ordered,section),next=old+direction;
  if(old<0||next<0||next>=ordered.Length)return;
  (ordered[old],ordered[next])=(ordered[next],ordered[old]);
  PlaceSections(group,ordered);SavePanelLayout();
 }
 private static void PlaceSections(StackPanel group,Expander[] ordered)
 {
  // Buttons between sections have fixed slots and must not consume a move or float to the top on reopen.
  var slots=group.Children.OfType<Expander>().Select(s=>group.Children.IndexOf(s)).ToArray();
  for(int i=slots.Length-1;i>=0;i--)group.Children.RemoveAt(slots[i]);
  for(int i=0;i<slots.Length;i++)group.Children.Insert(slots[i],ordered[i]);
 }
}
