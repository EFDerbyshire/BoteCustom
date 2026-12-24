import json,copy,sys
src,dst=sys.argv[1],sys.argv[2]
m=json.loads(open(src,encoding='utf-8-sig').read())
GO="UnityEngine.GameObject, UnityEngine.CoreModule"
rename={ # 0.35 replaced the *_dusty / ShellSplash impact effects with per-surface prefabs
 "40mm_hit_dusty":"grenadeHit_dirt","bulletDust_small":"bulletHit_dirt","cannonHit_100mm_dusty":"cannonHit_100mm_dirt",
 "cannonHit_50mm_dusty":"cannonHit_50mm_dirt","groundHit_20mm":"cannonHit_20mm_dirt","railgunHit_dusty":"railgunHit_dirt",
 "bulletHit_small":"bulletHit_armour","ShellSplash_1kg":"cannonHit_50mm_water","ShellSplash_10kg":"cannonHit_100mm_water"}
concrete={"grenadeHit_dirt":"grenadeHit_concrete","bulletHit_dirt":"bulletHit_concrete","cannonHit_100mm_dirt":"cannonHit_100mm_concrete",
 "cannonHit_50mm_dirt":"cannonHit_50mm_concrete","cannonHit_20mm_dirt":"cannonHit_20mm_concrete","railgunHit_dirt":"railgunHit_concrete"}
def setasset(ga,name,typ):
    ga['asset'].update(name=name,locator=name,type=typ); ga['id']=f"{name}|{typ}"
for p in m['Patches']:
    a=p['GameAsset']['asset']
    if a['name'] in rename: setasset(p['GameAsset'],rename[a['name']],a['type'])
    if a['type'].startswith('UnityEngine.PhysicMaterial,'): setasset(p['GameAsset'],a['name'],a['type'].replace('PhysicMaterial','PhysicsMaterial'))
    if a['name']=='radarblip1':  # RadarWarning.radarWarningExisting was split into Detected/NotDetected/Targeted
        locs=[]
        for l in p['PatchLocations']:
            for member,clip in [("radarWarningDetected","radarblip_detected"),("radarWarningNotDetected","radarblip_undectected"),("radarWarningTargeted","radarblip_targeted")]:
                l2=copy.deepcopy(l); l2['memberPath']=member; locs.append((clip,l2))
        p['_replace']=locs
# new Gun.impactEffectConcrete field: give each gun the concrete twin of its ground effect
newp=[]
for p in m['Patches']:
    n=p['GameAsset']['asset']['name']
    if n in concrete:
        for l in p['PatchLocations']:
            if l['memberPath']=='impactEffectGround':
                l2=copy.deepcopy(l); l2['memberPath']='impactEffectConcrete'; newp.append((concrete[n],l2))
for p in m['Patches']:
    newp+=p.pop('_replace',[])
m['Patches']=[p for p in m['Patches'] if p['GameAsset']['asset']['name']!='radarblip1']
tmpl=m['Patches'][0]
for clip,loc in newp:
    typ=GO if 'Hit' in clip else "UnityEngine.AudioClip, UnityEngine.AudioModule"
    ex=[p for p in m['Patches'] if p['GameAsset']['asset']['name']==clip and p['GameAsset']['asset']['type']==typ]
    if ex: ex[0]['PatchLocations'].append(loc); continue
    p=copy.deepcopy(tmpl); p['PatchLocations']=[loc]; setasset(p['GameAsset'],clip,typ); m['Patches'].append(p)
# merge patches whose game asset now coincides
merged={}
for p in m['Patches']:
    k=(p['GameAsset']['id'],p['GameAsset']['hierarchyPath'],p['GameAsset']['componentType'],p['GameAsset']['memberPath'],p.get('SourceBundle'))
    if k in merged: merged[k]['PatchLocations']+=p['PatchLocations']
    else: merged[k]=p
m['Patches']=list(merged.values())
m['gameVersion']='0.35'
open(dst,'w',encoding='utf-8').write(json.dumps(m,indent=4))
ids=[p['GameAsset']['id'] for p in m['Patches']]
assert len(ids)==len(m['Patches'])
print(len(m['Patches']),'patches')
