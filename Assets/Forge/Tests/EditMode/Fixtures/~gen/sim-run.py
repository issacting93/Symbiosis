# The five sim-*.json fixtures. Run from the folder that holds tables.txt and sim-tables.json (from sim-tables.js):
#   python3 sim-run.py <path to the built gold binary> <out dir>
import json,subprocess,os,sys
t=json.load(open('sim-tables.json')); idx={k:i for i,k in enumerate(t['keys'])}
def want(d): return ','.join('%d:%d'%(idx[k],v) for k,v in d.items())
arena=dict(hunter=5,rogue=3,dragon=3,eel=2,angler=2,pincer=3,jelly=3,siphon=2,koi=16,swift=8,puffer=6,moth=5,leech=4,serpent=6,wisp=10,worm=3)
arena.update({'chain-colony':2,'carapace-strider':2})
G=sys.argv[1]
small=dict(hunter=2,rogue=2,dragon=1,eel=1,angler=1,pincer=2,jelly=2,siphon=1,koi=5,swift=3,puffer=2,moth=2,leech=2,serpent=3,wisp=4,worm=2,manta=1)
small['plated-scavenger']=1
runs=[('sim-small',['31','0','220','2400','1','1','0'],{'WANT':want(small),'FEATURES':'1','MAXPAIRS':'40'}),
      ('sim-mixed60',['7','60','560','1500','1','1','0,150'],{}),
      ('sim-mixed220',['4242','220','900','900','1','1','0'],{'MAXPAIRS':'2'}),
      ('sim-arena',['99','0','300','1200','1','1','0'],{'WANT':want(arena),'MAXPAIRS':'6'}),
      ('sim-diet',['11','0','330','1200','2','1','0'],{'WANT':want(arena),'MAXPAIRS':'6'})]
out_dir=sys.argv[2]
for name,a,env in runs:
    e=dict(os.environ); e.update(env)
    out=subprocess.run([G,'tables.txt',name]+a,capture_output=True,text=True,env=e)
    open(os.path.join(out_dir,name+'.json'),'w').write(out.stdout); print(out.stderr.strip(), os.path.getsize(os.path.join(out_dir,name+'.json')))
    d=json.loads(out.stdout); print('   pairs at', [s['step'] for s in d['snaps']][::2])
