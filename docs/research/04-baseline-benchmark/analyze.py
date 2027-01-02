"""Offline reproducible baseline analysis. Python 3.10+, standard library only.
Run from anywhere. Original evidence is read-only. Do not run with python -O.
"""
from pathlib import Path, PurePosixPath
from collections import defaultdict, Counter
from statistics import mean, median
import argparse
import bisect
import csv
import hashlib
import html
import json
import math
import zipfile

ROOT = Path(__file__).resolve().parent
EVIDENCE = ROOT / 'evidence'
NATIVE_RUNS = ['175249-6eaa5c34', '175410-a52d2dfb', '175456-9aa7b5e7',
               '180217-a59c54f4', '180746-b89132d6']
NATIVE_COMMIT = 'f990e18925ff8380d2d0e17a9e4988990b40aa80'
APP_COMMIT = '629fc0e39568476d9187c8dbe0bdda1fe50ec06f'
NATIVE_SHA = 'CBE2418E60E3868E1A8EE8D9923ECF946BF104A49A2F87530E89FBA423A4AD7D'
APP_SHA = '42D7C1436319C26743F961D81231F1825B798ED9FFA2C58A3B0C9FDE63711C5C'
RELAY_SHA = 'B9D8FDFF5AC447C986EE767080E5D30570676830126B5CE172935E9156314618'
DIGESTS = {'qwen2.5:3b': '357c53fb659c5076de1d65ccb0b397446227b71a42be9d1603d46168015c9e4b',
           'qwen3.5:9b': '56671c2ab9385f9cfcb404638e32cd62d88e3501d44822208363c010179a3c90'}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def near(a, b):
    return math.isclose(a, b, rel_tol=0, abs_tol=1e-6)


def chars(s):
    return len(s.encode('utf-16-le')) // 2


def verify_manifest():
    manifest = json.loads((EVIDENCE / 'manifest.json').read_bytes())
    count = 0
    for entry in manifest['files']:
        path = EVIDENCE / entry['file']
        data = path.read_bytes()
        require(len(data) == entry['bytes'] and sha(data) == entry['sha256'], str(path))
        if 'members' in entry:
            with zipfile.ZipFile(path) as z:
                names = [n for n in z.namelist() if not n.endswith('/')]
                require(len(names) == len(set(names)) and set(names) == {m['file'] for m in entry['members']}, str(path))
                for m in entry['members']:
                    n = PurePosixPath(m['file'])
                    require(not n.is_absolute() and '..' not in n.parts, str(n))
                    b = z.read(str(n))
                    require(len(b) == m['bytes'] and sha(b) == m['sha256'], f'{path}:{n}')
                    count += 1
    return count


def runtime(before, after, row):
    require(len(before['models']) == int(row['expectResident']) and len(after['models']) == 1, 'residency')
    for m in before['models'] + after['models']:
        require((m['name'], m['digest'], m['size_vram'], m['context_length'], m['runner']) ==
                (row['model'], DIGESTS[row['model']], 0, 4096, 'llamacpp'), 'runtime identity')
    require(after['models'][0]['size'] == row['runtimeSizeBytes'], 'runtime size')


def terminal(body, stream, model):
    records = [json.loads(b) for b in body.splitlines() if b.strip()] if stream else [json.loads(body)]
    require(bool(records) and all(j['model'] == model and 'error' not in j for j in records), 'native model/error')
    require(all(j.get('done') is False for j in records[:-1]) and records[-1].get('done') is True, 'native done')
    n = records[-1]
    for k in ('total_duration', 'load_duration', 'prompt_eval_count', 'prompt_eval_duration', 'eval_count', 'eval_duration', 'prompt_eval_cached_count'):
        require(type(n[k]) is int and n[k] >= 0, k)
    require(n['prompt_eval_cached_count'] <= n['prompt_eval_count'] and n['eval_duration'] > 0 and n['eval_count'] > 0, 'native counters')
    return n, ''.join(j.get('message', {}).get('content', '') for j in records), ''.join(j.get('message', {}).get('thinking', '') for j in records), len(records)


def native():
    out = []
    report_count = 0
    with zipfile.ZipFile(EVIDENCE / 'native-main.zip') as z:
        for exp, suffix in enumerate(NATIVE_RUNS, 1):
            root = f'ollama-benchmark-20270102-{suffix}/'
            r = json.loads(z.read(root + 'report.json'))
            require(r['phase'] == 'Measurement' and r['serverVersion'] == r['expectedServerVersion'] == '0.40.26' and r['gitCommit'] == NATIVE_COMMIT and not r['gitDirty'] and r['scriptSha256'] == NATIVE_SHA and r['runError'] is None and r['cleanupError'] is None, root)
            require(r['options'] == dict(num_ctx=4096,num_gpu=0,num_predict=1024 if exp==5 else 256,temperature=0,top_p=.9,top_k=40,seed=42,presence_penalty=0,frequency_penalty=0,repeat_penalty=1.0), root+' options')
            require(r['mode']=='Streaming' and r['promptSet']=='Mixed' and r['repetitions']==5 and r['keepAlive']=='10m' and r['condition']==['Cold','WarmVaried','Repeated','WarmVaried','WarmVaried'][exp-1],root+' design')
            profile = {p['id']: p for p in r['profiles']}
            prompts = {p['id']: p['text'] for p in r['prompts'] + [r['warmupPrompt']]}
            refs = {}
            for i, x in enumerate(r['results'], 1):
                d = root + x['sampleDirectory'] + '/'
                load = lambda name: json.loads(z.read(d + name))
                require(x['index'] == i and x['measurementValid'] and x['statusCode'] == 200 and x['error'] is None and x['environmentError'] is None and load('measurement.json') == x, d)
                for name, key in [('request.json','requestSha256'), ('response.ndjson','responseSha256')]:
                    require(sha(z.read(d + name)).upper() == x[key], d + name)
                q = load('request.json'); p = profile[x['profile']]
                expected = dict(model=p['model'], stream=True, keep_alive=r['keepAlive'], messages=[dict(role='user', content=prompts[x['promptId']])], options=r['options'])
                if p['think'] is not None: expected['think'] = p['think']
                require(q == expected and p['digest'] == DIGESTS[x['model']], d + ' request')
                runtime(load('runtime-before.json'), load('runtime-after.json'), x)
                n, text, thinking, _ = terminal(z.read(d+'response.ndjson'), True, x['model'])
                require(all(n[k] == v for k,v in x['native'].items()) and n['done_reason'] == x['doneReason'], d + ' terminal')
                decoded = load('decoded.json')
                require((text, thinking) == (decoded['content'], decoded['thinking']) and (chars(text), chars(thinking)) == (x['contentChars'], x['thinkingChars']), d + ' decoded')
                records=[json.loads(line) for line in z.read(d+'response.ndjson').splitlines() if line.strip()]
                chunks=decoded['chunks']
                require(len(records)==len(chunks),d+' chunk count')
                times=[c['observedMs'] for c in chunks]
                require(times==sorted(times) and times[-1]==x['terminalMs'],d+' chunk times')
                for j,(c,record) in enumerate(zip(chunks,records),1):
                    message=record.get('message',{})
                    require((c['index'],c['done'],c['contentChars'],c['thinkingChars'])==(j,record['done'],chars(message.get('content','')),chars(message.get('thinking',''))),d+' chunk shape')
                for field,selector in [('firstContentMs',lambda m:bool(m.get('content'))),('firstNonWhitespaceContentMs',lambda m:bool(m.get('content','').strip())),('firstThinkingMs',lambda m:bool(m.get('thinking'))),('firstGeneratedFragmentMs',lambda m:bool(m.get('thinking') or m.get('content')))]:
                    first=next((c['observedMs'] for c,record in zip(chunks,records) if selector(record.get('message',{}))),None)
                    require(first==x[field],d+' '+field)
                require(bool(text.strip()) == x['finalTextPresent'] and bool(thinking) == x['thinkingObserved'], d + ' outcome')
                require(near(n['total_duration']/1e6,x['nativeTotalMs']) and near(n['eval_count']*1e9/n['eval_duration'],x['decodeTokensPerSecond']), d + ' metrics')
                require(x['headersMs'] <= x['firstGeneratedFragmentMs'] <= x['terminalMs'] <= x['totalMs'], d + ' timestamps')
                key=(x['profile'],x['promptId'])
                if x['samplePhase']=='prime': refs[key]=x['requestSha256']
                if r['condition']=='Repeated' and x['samplePhase']=='measurement': require(refs[key]==x['requestSha256'],d+' prime')
                out.append(dict(experiment=f'EXP-{exp:02}',condition=r['condition'],budget=r['options']['num_predict'],profile=x['profile'],prompt=x['promptId'],phase=x['samplePhase'],index=i,request_sha=x['requestSha256'],total_ms=x['totalMs'],native_ms=x['nativeTotalMs'],first_fragment_ms=x['firstGeneratedFragmentMs'],first_thinking_ms=x['firstThinkingMs'],ttfc_ms=x['firstContentMs'],load_ms=n['load_duration']/1e6,prefill_ms=n['prompt_eval_duration']/1e6,decode_ms=n['eval_duration']/1e6,prompt_tokens=n['prompt_eval_count'],cached_tokens=n['prompt_eval_cached_count'],generated_tokens=n['eval_count'],finish=n['done_reason'],final_text=text,thinking_chars=chars(thinking)))
            report_count += 1
    measured=[x for x in out if x['phase']=='measurement']
    require(len(out)==60 and len(measured)==45 and report_count==5,'native cardinality')
    for p in ('P01','P02'):
        for q in ('Q01','Q02','Q03','Q04','Q05'):
            group=[x for x in measured if x['profile']==p and x['prompt']==q and x['experiment'] in ('EXP-01','EXP-02','EXP-03')]
            require(len(group)==3 and len({x['request_sha'] for x in group})==1,'matched native prompt')
    return out


def application():
    samples=[]; pairs=[]
    with zipfile.ZipFile(EVIDENCE/'application-main.zip') as z:
        r=json.loads(z.read('report.json'))
        require(r['phase']=='Measurement' and r['passed'] and r['runError'] is None and r['cleanupError'] is None and r['gitCommit']==APP_COMMIT and not r['gitDirty'] and r['scriptSha256']==APP_SHA and r['relaySourceSha256']==RELAY_SHA and r['serverVersion']==r['expectedServerVersion']=='0.40.26' and r['captureMode']=='deferred-v1','application report')
        require(r['model']=='qwen2.5:3b' and r['digest']==DIGESTS[r['model']] and r['condition']=='WarmRepeated' and r['generationOptions']==dict(temperature=0,topP=.9,topK=40,seed=42,maxOutputTokens=256) and r['promptCount']==5 and r['pairsPerPrompt']==4, 'application design')
        refs={}
        for i,x in enumerate(r['results'],1):
            d=x['sampleDirectory']+'/'
            load=lambda name:json.loads(z.read(d+name))
            require(x['index']==i and x['statusCode']==200 and x['measurementValid'] and x['error'] is None and load('measurement.json')==x,d)
            for name,key in [('client-request.json','clientRequestSha256'),('client-response.body','clientResponseSha256'),('upstream/request.json','originalRequestSha256'),('upstream/effective-request.json','effectiveRequestSha256'),('upstream/response.body','upstreamResponseSha256')]:
                require(sha(z.read(d+name)).upper()==x[key],d+name)
            cap=load('upstream/capture.json'); require(cap['index']==i and cap['upstreamStatus']==200 and cap['cpuOptionInserted'] and cap['bodyReadComplete'] and cap['error'] is None,d+' capture')
            for key,ref in [('requestSha256','originalRequestSha256'),('effectiveRequestSha256','effectiveRequestSha256'),('responseSha256','upstreamResponseSha256')]:require(cap[key]==x[ref],d+key)
            orig=load('upstream/request.json'); eff=load('upstream/effective-request.json'); stream=x['mode']=='Streaming'; prompt=next(p['text'] for p in r['prompts'] if p['id']==x['promptId'])
            require(orig==dict(model=r['model'],messages=[dict(role='user',content=prompt)],options=dict(num_ctx=4096,num_predict=256,temperature=0,top_p=.9,top_k=40,seed=42),stream=stream,CustomHeaders={}) and eff=={**orig,'options':{**orig['options'],'num_gpu':0}},d+' request shape')
            if x['arm']=='Application':require(load('client-request.json')==dict(message=prompt,options=r['generationOptions']),d+' public request')
            else:require(z.read(d+'client-request.json')==z.read(d+'upstream/request.json'),d+' replay request')
            key=(x['mode'],x['promptId']); identity=x['originalRequestSha256'],x['effectiveRequestSha256']
            if x['samplePhase']=='discovery':refs[key]=identity
            require(refs[key]==identity,d+' request identity')
            runtime(load('runtime-before.json'),load('runtime-after.json'),{**x,'model':r['model']})
            up=z.read(d+'upstream/response.body'); body=z.read(d+'client-response.body'); n,text,thinking,num=terminal(up,stream,r['model'])
            require(not thinking and n==x['native'] and n['done_reason']=='stop' and text.strip(),d+' native')
            if x['arm']=='Replay':require(body==up,d+' replay body')
            reads=load('client-reads.json'); offsets=[a['endOffset'] for a in reads]; times=[a['observedMs'] for a in reads]
            require(offsets[-1]==len(body) and offsets==sorted(set(offsets)) and times==sorted(times) and x['headersMs']<=times[0]<=times[-1]<=x['totalMs'],d+' reads')
            if not stream:
                public=json.loads(body)['response'] if x['arm']=='Application' else text
                require(all(x[k] is None for k in ('firstContentMs','firstNonWhitespaceContentMs','terminalMs','frameCount')),d+' buffered times')
            else:
                frames=[]; parts=[]; off=0; fragments=[]
                for line in body.splitlines(keepends=True):
                    off+=len(line); s=line.rstrip(b'\r\n').decode(); obs=times[bisect.bisect_left(offsets,off)] if line.endswith(b'\n') else x['totalMs']
                    if x['arm']=='Application':
                        if s:parts.append(s);continue
                        if not parts:continue
                        require(len(parts)==2 and parts[0].startswith('event: ') and parts[1].startswith('data: '),d+' SSE')
                        event=parts[0][7:]; obj=json.loads(parts[1][6:]); parts=[]; done=event=='completed'; frag='' if done else obj['text'];require(event in ('delta','completed') and (obj=={} if done else bool(frag)),d+' event')
                    else:
                        if not s.strip():continue
                        obj=json.loads(s);frag=obj.get('message',{}).get('content','');done=obj['done']
                    frames.append(dict(index=len(frames)+1,observedMs=obs,contentChars=chars(frag),terminal=done));fragments.append(frag)
                require(not parts and frames==load('client-frames.json') and len(frames)==x['frameCount'] and [f['terminal'] for f in frames]==[False]*(len(frames)-1)+[True],d+' frames')
                require(near(next(f['observedMs'] for f,s in zip(frames,fragments) if s),x['firstContentMs']) and near(next(f['observedMs'] for f,s in zip(frames,fragments) if s.strip()),x['firstNonWhitespaceContentMs']) and near(frames[-1]['observedMs'],x['terminalMs']),d+' frame times');public=''.join(fragments)
            decoded=load('decoded.json');require(public==text==decoded['content'] and chars(text)==x['contentChars'] and decoded['nativeRecordCount']==num,d+' text')
            require(near(n['total_duration']/1e6,x['nativeTotalMs']) and near(x['totalMs']-x['nativeTotalMs'],x['clientMinusNativeMs']),d+' residual')
            samples.append(dict(index=i,mode=x['mode'],prompt=x['promptId'],arm=x['arm'],phase=x['samplePhase'],pair=x['pairIndex'],request_sha=x['effectiveRequestSha256'],total_ms=x['totalMs'],native_ms=x['nativeTotalMs'],residual_ms=x['clientMinusNativeMs'],ttfc_ms=x['firstContentMs'],prompt_tokens=n['prompt_eval_count'],cached_tokens=n['prompt_eval_cached_count'],generated_tokens=n['eval_count'],final_text=text))
        for j,p in enumerate(r['pairs']):
            a,b,aw,bw=[samples[p[k]-1] for k in ('applicationIndex','replayIndex','applicationWarmupIndex','replayWarmupIndex')]
            require(a['arm']==aw['arm']=='Application' and b['arm']==bw['arm']=='Replay' and a['index']==aw['index']+1 and b['index']==bw['index']+1 and a['phase']==b['phase']=='measurement' and aw['phase']==bw['phase']=='warmup','pair indices')
            require((a['index']<b['index'])==(j%2==0) and p['order']==(['Application','Replay'] if j%2==0 else ['Replay','Application']),'pair order')
            require(all((s['mode'],s['prompt'],s['pair'])==(p['mode'],p['promptId'],p['pairIndex']) for s in (a,b,aw,bw)),'pair key')
            require(len({s['request_sha'] for s in (a,b,aw,bw)})==1 and len({s['final_text'] for s in (a,b,aw,bw)})==1,'pair text/request')
            require(all(a[k]==b[k] for k in ('prompt_tokens','cached_tokens','generated_tokens')) and a['cached_tokens']>0 and p['comparable'],'pair comparability')
            cd=a['total_ms']-b['total_ms'];nd=a['native_ms']-b['native_ms'];rd=a['residual_ms']-b['residual_ms'];td=a['ttfc_ms']-b['ttfc_ms'] if a['ttfc_ms'] is not None else None
            require(all(near(v,p[k]) for k,v in [('clientDeltaMs',cd),('nativeDeltaMs',nd),('residualDeltaMs',rd)]) and (td is None and p['ttfcDeltaMs'] is None or td is not None and near(td,p['ttfcDeltaMs'])),'pair arithmetic')
            pairs.append(dict(mode=p['mode'],prompt=p['promptId'],pair=p['pairIndex'],order='/'.join(p['order']),application_index=a['index'],replay_index=b['index'],generated_tokens=a['generated_tokens'],application_total_ms=a['total_ms'],replay_total_ms=b['total_ms'],application_residual_ms=a['residual_ms'],replay_residual_ms=b['residual_ms'],client_delta_ms=cd,native_delta_ms=nd,residual_delta_ms=rd,application_ttfc_ms=a['ttfc_ms'],replay_ttfc_ms=b['ttfc_ms'],ttfc_delta_ms=td))
    require(len(samples)==170 and len(pairs)==40 and Counter(s['phase'] for s in samples)=={'discovery':10,'warmup':80,'measurement':80},'application counts')
    require(Counter((p['mode'],p['prompt'],p['order']) for p in pairs)=={(m,q,o):2 for m in ('Buffered','Streaming') for q in ('Q01','Q02','Q03','Q04','Q05') for o in ('Application/Replay','Replay/Application')},'balanced groups')
    return samples,pairs


def percentile(values,p):
    v=sorted(values); i=(len(v)-1)*p; lo=math.floor(i);hi=math.ceil(i);return v[lo]+(v[hi]-v[lo])*(i-lo)


def stats(native_rows,pairs):
    ng=defaultdict(list);ag=defaultdict(list)
    for x in native_rows:
        if x['phase']=='measurement':ng[(x['experiment'],x['condition'],x['profile'],x['budget'])].append(x)
    for p in pairs:
        ag[(p['mode'],'ALL')].append(p);ag[(p['mode'],p['prompt'])].append(p)
    ns=[];aps=[]
    for (e,c,p,b),g in sorted(ng.items()):
        t=[x['ttfc_ms'] for x in g if x['ttfc_ms'] is not None]
        ns.append(dict(experiment=e,condition=c,profile=p,budget=b,n=len(g),final_text_count=sum(bool(x['final_text'].strip()) for x in g),mean_total_ms=mean(x['total_ms'] for x in g),median_total_ms=median(x['total_ms'] for x in g),mean_first_fragment_ms=mean(x['first_fragment_ms'] for x in g),ttfc_n=len(t),mean_ttfc_ms=mean(t) if t else None,median_ttfc_ms=median(t) if t else None,mean_load_ms=mean(x['load_ms'] for x in g),mean_prefill_ms=mean(x['prefill_ms'] for x in g),decode_tok_s=1000*sum(x['generated_tokens'] for x in g)/sum(x['decode_ms'] for x in g),generated_tokens=sum(x['generated_tokens'] for x in g),prompt_tokens=sum(x['prompt_tokens'] for x in g),cached_tokens=sum(x['cached_tokens'] for x in g)))
    for (m,q),g in sorted(ag.items()):
        v=[x['residual_delta_ms'] for x in g];row=dict(mode=m,prompt=q,n=len(g),mean_residual_delta_ms=mean(v),median_residual_delta_ms=median(v),p95_residual_delta_ms=percentile(v,.95),min_residual_delta_ms=min(v),max_residual_delta_ms=max(v),positive_count=sum(x>0 for x in v))
        for k in ('application_total_ms','replay_total_ms','application_residual_ms','replay_residual_ms','client_delta_ms','native_delta_ms','application_ttfc_ms','replay_ttfc_ms','ttfc_delta_ms'):
            vals=[x[k] for x in g if x[k] is not None];row['mean_'+k]=mean(vals) if vals else None
        row['median_ttfc_delta_ms']=median([x['ttfc_delta_ms'] for x in g]) if m=='Streaming' else None
        aps.append(row)
    return ns,aps


def quality(native_rows, app_rows):
    groups=defaultdict(Counter)
    for label,rows in [('native',native_rows),('application',app_rows)]:
        for row in rows:
            if row['phase']=='measurement':groups[(row['prompt'],row['final_text'])][label]+=1
    manual=json.loads((ROOT/'quality-review.json').read_text(encoding='utf-8'))
    annotated={(row['prompt'],row['text']):row for row in manual['answers']}
    require(set(annotated)==set(groups) and len(annotated)==len(manual['answers']),'manual quality review coverage')
    return [dict(prompt=q,verdict=annotated[q,t]['verdict'],native_count=counts['native'],application_count=counts['application'],final_text=t,comment_en=annotated[q,t]['comment_en'],comment_ru=annotated[q,t]['comment_ru']) for (q,t),counts in sorted(groups.items())]


def csv_out(path,rows):
    with path.open('w',encoding='utf-8',newline='') as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0]),lineterminator='\n');w.writeheader();w.writerows(rows)


def chart(path,title,labels,values,unit):
    # Accessible static SVG with signed bars and exact values; no plot dependencies.
    width=920;h=86+38*len(labels);left=300;right=100;plot=width-left-right;lo=min(0,min(values));hi=max(0,max(values));span=hi-lo or 1
    pos=lambda v:left+(v-lo)/span*plot
    items=[f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{h}" viewBox="0 0 {width} {h}" role="img"><title>{html.escape(title)}</title><rect width="100%" height="100%" fill="#fff"/><g font-family="Arial,sans-serif" fill="#172536"><text x="20" y="30" font-size="20" font-weight="bold">{html.escape(title)}</text><line x1="{pos(0)}" x2="{pos(0)}" y1="45" y2="{h-20}" stroke="#8191a0"/>']
    for i,(l,v) in enumerate(zip(labels,values)):
        y=55+i*38;items.append(f'<text x="{left-12}" y="{y+15}" text-anchor="end" font-size="13">{html.escape(l)}</text><rect x="{min(pos(0),pos(v))}" y="{y}" width="{abs(pos(v)-pos(0))}" height="21" rx="2" fill="#367d91"/><text x="{width-10}" y="{y+15}" text-anchor="end" font-size="13">{v:.3f} {unit}</text>')
    path.write_text(''.join(items)+'</g></svg>\n',encoding='utf-8')


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--output',type=Path,default=ROOT/'results');args=parser.parse_args()
    count=verify_manifest();n=native();a,p=application();ns,aps=stats(n,p);out=args.output;out.mkdir(parents=True,exist_ok=True)
    for name,rows in [('native-samples.csv',n),('application-samples.csv',a),('application-pairs.csv',p),('native-summary.csv',ns),('application-summary.csv',aps),('quality-review.csv',quality(n,a))]:csv_out(out/name,rows)
    chart(out/'native-latency.svg','Native mean total latency',[f"{x['experiment']} {x['profile']} {x['budget']}" for x in ns],[x['mean_total_ms']/1000 for x in ns],'s')
    chart(out/'application-residual.svg','Mean paired residual delta',[f"{x['mode']} {x['prompt']} (n={x['n']})" for x in aps],[x['mean_residual_delta_ms'] for x in aps],'ms')
    print(f'PASS: {count} archive members verified; 60 native requests (45 measured); 170 application requests (80 measured), 40 comparable pairs; 970 primary entity hashes.')
    print('Derived results:',out)

if __name__=='__main__':main()
