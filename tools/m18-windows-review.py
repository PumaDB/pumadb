import subprocess,json,hashlib
from pathlib import Path
root=Path(__file__).resolve().parents[1]
folder=root/'artifacts/qualification/m18-final-windows'
commands=[]
for prefix,runner,baseline,extra in [
 ('review','run-m15-foundations.py','m18-host-start',['--only','m5-prepare','extensions','fts-merge']),
 ('prepare-identical','run-m15-foundations.py','m18-host-final',['--only','m5-prepare']),
 ('common-review-default','run-m18-common-control.py','m18-host-start',['--runtime','default']),
 ('common-identical-default','run-m18-common-control.py','m18-host-final',['--runtime','default'])]:
 p='m18-final-windows-'+prefix
 command=['python','tools/'+runner,'--baseline','artifacts/performance/'+baseline,'--current','artifacts/performance/m18-host-final','--prefix',p,*extra]
 with (folder/(prefix+'.log')).open('x',encoding='utf-8') as log:subprocess.run(command,cwd=root,stdout=log,stderr=subprocess.STDOUT,check=True)
 commands.append(command);print(prefix,'complete',flush=True)
 subprocess.run(['python','tools/report-m15-foundations.py','--prefix',p,'--allow-plan-changes','--title','M18 Windows '+prefix,'--overview','performance-m18.md'],cwd=root,check=True)
(folder/'review.json').write_text(json.dumps(dict(complete=True,commands=commands,scriptSha256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest()),indent=2)+'\n')
