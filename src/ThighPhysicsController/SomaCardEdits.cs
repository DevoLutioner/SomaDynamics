using System.Collections.Generic;

namespace ThighPhysicsController;

public sealed partial class ThighController
{
    private const string SceneEditKey = "scene_body_edited";
    private string _studioCard;
    private bool _sceneBodyEdited;

    internal bool IsFemale => ChaControl != null && ((ChaInfo)ChaControl).chaFile?.parameter?.sex == 1;
    internal bool SameCard(ThighController other) => other != null &&
        !string.IsNullOrEmpty(_studioCard) && _studioCard == other._studioCard;

    internal void WriteBodyValues(Dictionary<string,object> d, int scope=SomaCardEdits.Body)
    {
        if ((scope & SomaCardEdits.Thigh)!=0) ThighParams.WritePart(d,"",Params);
        if ((scope & SomaCardEdits.Arm)!=0) ThighParams.WritePart(d,"arm_",ArmParams);
        if ((scope & SomaCardEdits.Belly)!=0) ThighParams.WritePart(d,"belly_",BellyParams);
        if ((scope & SomaCardEdits.Breast)!=0) NativeBustProfile.Write(d,"breast_",BreastProfile);
        if ((scope & SomaCardEdits.Butt)!=0) NativeBodyParams.WritePart(d,"butt_",ButtParams);
    }

    internal void StageStudioBody(Dictionary<string,object> edits,int scope)
    {
        bool firstEdit = !_sceneBodyEdited;
        _sceneBodyEdited = true;
        // Detach shared card data before editing a scene copy. Preserve unrelated keys.
        var current = GetExtendedData(false);
        if (current == null || !ReferenceEquals(current,_stagedCard))
        {
            _stagedCard = new ExtensibleSaveFormat.PluginData { version = current?.version ?? 0 };
            if (current?.data != null) _stagedCard.data = new Dictionary<string,object>(current.data);
        }
        if (firstEdit || !ReferenceEquals(current,_stagedCard) || scope == SomaCardEdits.Body)
            WriteBodyValues(_stagedCard.data);
        else
            foreach (var change in edits) _stagedCard.data[change.Key] = change.Value;
        _stagedCard.data[SceneEditKey] = true;
        if (!ReferenceEquals(current,_stagedCard)) SetExtendedData(_stagedCard);
    }

    internal void CopyBodyChanges(Dictionary<string,object> edits, int scope)
    {
        bool reset = edits.ContainsKey("gp") || edits.ContainsKey("arm_gp") || edits.ContainsKey("belly_gp");
        if (reset) ClearDeformation();
        const int version=ThighParams.DataVersion;
        if ((scope & SomaCardEdits.Thigh)!=0) ThighParams.ReadPart(edits,"",Params,version);
        if ((scope & SomaCardEdits.Arm)!=0) ThighParams.ReadPart(edits,"arm_",ArmParams,version);
        if ((scope & SomaCardEdits.Belly)!=0) ThighParams.ReadPart(edits,"belly_",BellyParams,version);
        if ((scope & SomaCardEdits.Breast)!=0) NativeBustProfile.Read(edits,"breast_",BreastProfile,version);
        if ((scope & SomaCardEdits.Butt)!=0) NativeBodyParams.ReadPart(edits,"butt_",ButtParams,version);
        Apply(reset);
        StageStudioBody(edits,scope);
    }
}

// Snapshot only the editable panel on input events. Do not poll or copy live
// solver state, pose, clothing or unrelated plugin data.
internal sealed class SomaCardEdits
{
    internal const int Thigh=1,Arm=2,Belly=4,Breast=8,Butt=16,Body=31;
    private ThighController _actor;
    private int _scope;
    private readonly Dictionary<string,object> _before=new Dictionary<string,object>();
    private readonly Dictionary<string,object> _after=new Dictionary<string,object>();
    private readonly Dictionary<string,object> _changes=new Dictionary<string,object>();

    private void Capture(Dictionary<string,object> d)
    {
        d.Clear();
        _actor.WriteBodyValues(d,_scope);
    }

    internal void Begin(ThighController actor,int scope)
    {
        _actor=actor;
        _scope=scope;
        Capture(_before);
    }

    internal void Unify(ThighController actor,List<ThighController> roster)
    {
        _actor=actor;
        _scope=Body;
        _before.Clear();
        Finish(roster,true);
    }

    internal void Finish(List<ThighController> roster,bool link)
    {
        var source=_actor;
        if (source==null) return;
        Capture(_after);
        _actor=null;
        _changes.Clear();
        foreach (var p in _after)
            if (!_before.TryGetValue(p.Key,out var prev) || !Equals(prev,p.Value)) _changes.Add(p.Key,p.Value);
        if (_changes.Count==0) return;
        source.StageStudioBody(_changes,_scope);
        if (!link) return;
        foreach (var c in roster)
        {
            if (c==source || !source.SameCard(c)) continue;
            c.CopyBodyChanges(_changes,_scope);
        }
    }
}
