"""Read retained WPF draw logs. Preserve legacy probes; enhanced hashes are separate, never display FPS."""
import argparse, hashlib, json, math, statistics
from pathlib import Path

def rows(p):
    return [json.loads(s) for s in p.read_text(encoding="utf-8-sig").splitlines() if s]
def stats(a):
    s=sorted(a)
    return None if not s else {"n":len(s),"p50":statistics.median(s),"p95":s[math.ceil(.95*len(s))-1],"maximum":max(s)}
def analyze(root):
    base=root/"drag-evidence" if (root/"drag-evidence").exists() else root
    events=rows(base/"drawing.jsonl"); inputs=rows(base/"input.jsonl"); frequency=events[0]["data"]["frequency"]
    assert events[0]["kind"]=="observer" and frequency>0
    launch=json.loads((base/("launch.json" if (base/"launch.json").exists() else "exposure-launch.json")).read_text(encoding="utf-8-sig"))
    assert launch["Id"]==events[0]["data"]["pid"]
    starts=[e for e in events if e["kind"]=="drag-start"]; report=[]
    for i,start in enumerate(starts):
        end=starts[i+1]["ticks"] if i+1<len(starts) else math.inf
        group=[e for e in events if start["ticks"]<e["ticks"]<end]
        releases=[e for e in group if e["kind"]=="mouse-up"]; assert len(releases)==1
        release=releases[0]; first=next(e["ticks"] for e in inputs if e["gesture"]==i and e["message"]==512 and e["buttons"]==1)
        images=[e for e in group if e["kind"]=="draw"]; held=[e for e in images if first<=e["ticks"]<release["ticks"]]
        prior=[e for e in events if e["kind"]=="draw" and e["ticks"]<first][-1]
        previous=prior["data"]["rgb"]; changes=0
        for frame in held:
            changes+=frame["data"]["rgb"]!=previous;previous=frame["data"]["rgb"]
        enhanced=[e for e in held if e["data"].get("pixelHash")]
        hashes=[e["data"]["pixelHash"] for e in enhanced]
        evidence=[e for e in held if e["data"].get("evidence")]
        publications=[e["data"]["evidence"]["Publication"] for e in evidence]
        report.append({"gesture":i,"heldMs":(release["ticks"]-first)*1000/frequency,"valueEvents":sum(e["kind"]=="value" and e["ticks"]<release["ticks"] for e in group),"drawObjectsHeld":len(held),"legacyConsecutiveProbeChanges":changes,"legacyDistinctProbeVectors":len({tuple(e["data"]["rgb"]) for e in held}),"fullHashDraws":len(enhanced),"fullDistinctHashes":len(set(hashes)) if hashes else None,"evidenceDraws":len(evidence),"publicationOrderRegression":sum(a>b for a,b in zip(publications,publications[1:])) if evidence else None,"supersededAtPublication":sum(e["data"]["evidence"]["InputRevision"]<e["data"]["evidence"]["LatestInputAtPublication"] for e in evidence) if evidence else None,"publicationToObservedDrawMs":stats([(e["ticks"]-e["data"]["evidence"]["PublishedTicks"])*1000/frequency for e in evidence]),"renderToPublicationMs":stats([(e["data"]["evidence"]["PublishedTicks"]-e["data"]["evidence"]["RenderStartedTicks"])*1000/frequency for e in evidence]),"observerProbeReadMs":stats([e["data"]["probeReadMs"] for e in enhanced]),"limits":"InputRevision older than latest during serial drag is bounded coalescing, not proof of wrong-frame overwrite. No display scanout or missing-frame total."})
    return {"processId":launch["Id"],"version":launch["version"],"recipeDigestScope":"Editor: frozen stack/look/film/MatchEngine after RC82 refinement; early diagnostic commits were stack-only. IndependentRaw: full definition. Read matching source before comparing pipelines.","clock":"posted input to ContextIdle retained Drawing; enhanced full hash adds measured observer work","sourceSha256":{n:hashlib.sha256((base/n).read_bytes()).hexdigest() for n in ("drawing.jsonl","input.jsonl")},"gestures":report}
if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__);p.add_argument("case",type=Path);p.add_argument("output",type=Path);a=p.parse_args()
    with a.output.open("x",encoding="utf-8") as f:json.dump(analyze(a.case),f,ensure_ascii=False,indent=2)
