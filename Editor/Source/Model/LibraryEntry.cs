namespace Gp200.Replica;

public sealed class LibraryEntry:System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    string displayLabel="";
    public string DisplayLabel=>displayLabel;
    internal void RefreshDisplayLabel(){string next=ToString();if(next==displayLabel)return;displayLabel=next;PropertyChanged?.Invoke(this,new(nameof(DisplayLabel)));}
    public required string Path {get;init;}
    public required byte[] Original {get;set;}
    public required PresetDocument Document {get;set;}
    public byte[]? EditingBaseline {get;set;}
    public Stack<byte[]> Undo {get;}=new();
    public Stack<byte[]> Redo {get;}=new();
    internal bool AcceptStoredSnapshot(PresetDocument stored,Catalog catalog)
    {
        if(LoopDraft.HasValue||PanDirty||ScenesDirty||DeviceSlot!=stored.Index||!PresetComparison.EquivalentFunctional(Document,stored,catalog))return false;
        Original=stored.ToBytes();EditingBaseline=stored.ToBytes();return true;
    }
    public bool DeviceSnapshot {get;init;}
    public int? DeviceSlot {get;init;}
    public bool ScenesDirty {get;private set;}
    public void MarkSceneCaptured()=>ScenesDirty=true;
    internal (uint Original,uint Desired)? LoopDraft {get;private set;}
    internal uint DisplayLoopWord=>LoopDraft?.Desired??Document.RoutingWord(1);
    internal void StageEndpoint(uint desired){
        uint original=LoopDraft?.Original??Document.RoutingWord(1);
        LoopDraft=desired==original?null:(original,desired);
    }
    internal PresetDocument WorkingCopy(){
        var copy=new PresetDocument(Document.ToBytes());
        if(LoopDraft is {} draft)copy.SetRoutingWord(1,draft.Desired);
        return copy;
    }
    internal bool PanDirty {get;set;}
    public void ConfirmSceneStore(){ScenesDirty=false;PanDirty=false;LoopDraft=null;}
    public void DiscardSceneChanges(){ScenesDirty=false;PanDirty=false;LoopDraft=null;}
    public bool Dirty=>LoopDraft.HasValue||PanDirty||ScenesDirty||PresetDirty;
    bool PresetDirty=>Undo.Count==0&&Document.ToBytes().AsSpan().SequenceEqual(DeviceSlot.HasValue?EditingBaseline??Original:Original)?false:DeviceSlot.HasValue?
        !PresetComparison.EquivalentStoredSettings(Document,new PresetDocument(EditingBaseline??Original),SharedCatalog)||Undo.Count>0&&!PresetComparison.EquivalentFunctional(Document,new PresetDocument(EditingBaseline??Original),SharedCatalog):
        !Document.ToBytes().SequenceEqual(Original);
    static Catalog SharedCatalog=>CatalogRuntime.Current;
    public string LibraryName=>DeviceSlot.HasValue?new PresetDocument(Original).Name:Document.Name;
    public override string ToString()=>$"{BankService.Position(DeviceSlot??Document.Index)}   {LibraryName}{(Dirty?DeviceSlot.HasValue?UiText.T("  • en edición"):"  •":"")}";
}
