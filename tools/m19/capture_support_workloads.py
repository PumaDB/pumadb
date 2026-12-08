#!/usr/bin/env python3
"""Full startup/ALTER generator and JSON monitoring workloads as separate companions."""
import argparse
import json
from pathlib import Path
import re
import subprocess
from admission import ROOT, sha
from host import compile_c, environment, fixture as executable, native_library

SOURCE=ROOT/'vendor/sqlite/source'


def capture(kind,folder):
    folder.mkdir(parents=True,exist_ok=False)
    script=folder/'workload.sql';commands=[]
    if kind=='startup-atrc':
        native=native_library(ROOT)
        for name in ['startup','atrc']:
            command = compile_c(ROOT, SOURCE/f'test/{name}.c', executable(folder, name))
            commands.append(command)
        for operation in ['init','run']:
            command=[str(executable(folder, 'startup')),operation,'--dbname',str(folder/'startup.db')]
            result=subprocess.run(command,check=True,capture_output=True,text=True);assert 'ERROR:' not in result.stdout,result.stdout
            (folder/(operation+'.log')).write_text(result.stdout+result.stderr, encoding='utf-8', newline='\n');commands.append(command)
        # startup.c deliberately contains Fossil view definitions referring
        # to unprefixed tables. Its contract is schema parsing, not ALTER of
        # that incomplete application schema. atrc takes a caller database;
        # give it an independently valid dependency-rich fixture.
        fixture="""CREATE TABLE audit(message TEXT);
CREATE TABLE docs(id INTEGER PRIMARY KEY,body TEXT,n INTEGER CHECK(n>=0),twice INTEGER GENERATED ALWAYS AS(n*2) STORED);
CREATE TABLE links(id INTEGER,doc INTEGER REFERENCES docs(id),PRIMARY KEY(id,doc)) WITHOUT ROWID;
CREATE INDEX docs_expr ON docs(length(body)) WHERE n>0;
CREATE VIEW joined AS SELECT d.id,d.body,l.id AS link FROM docs d LEFT JOIN links l ON d.id=l.doc;
CREATE TRIGGER docs_insert AFTER INSERT ON docs BEGIN INSERT INTO audit VALUES(new.body);END;
INSERT INTO docs(id,body,n) VALUES(1,'one',3),(2,'two',4);
INSERT INTO links VALUES(7,1),(8,2);
"""
        cli=executable(ROOT/'artifacts/native/m19-testfixture', 'sqlite3')
        subprocess.run([str(cli),str(folder/'atrc.db')],input=fixture,text=True,check=True)
        (folder/'atrc-fixture.sql').write_text(fixture, encoding='utf-8', newline='\n')
        command=[str(executable(folder, 'atrc')),str(folder/'atrc.db')]
        alters=subprocess.check_output(command,text=True);commands.append(command)
        (folder/'original-atrc.sql').write_text(alters, encoding='utf-8', newline='\n')
        assert alters.count('.schema --indent\n')==1
        original=(SOURCE/'test/startup.c').read_text()
        match=re.search(r'static const char zTestSchema\[\]\s*=\s*((?:"(?:\\.|[^"\\])*"\s*)+);',original)
        assert match
        schema=''.join(json.loads(m.group()) for m in re.finditer(r'"(?:\\.|[^"\\])*"',match.group(1)))
        import sqlite3
        from contextlib import closing
        with closing(sqlite3.connect(folder/'startup.db')) as db:
            drop=''.join('DROP '+kind.upper()+' "'+name.replace('"','""')+'";\n'
                for kind,name in db.execute("SELECT type,name FROM sqlite_schema WHERE type IN ('view','table') AND name NOT LIKE 'sqlite_%' ORDER BY type DESC,name"))
        script.write_text('-- begin test 1 full startup schema\nBEGIN;\n'+schema+'\nCOMMIT;\n-- end test 1\n'+
            '-- begin test 2 startup cold schema parse\n-- m19-open-app\nPRAGMA synchronous;\nSELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY type,name;\n-- m19-close-app\n-- end test 2\n'+
            '-- begin test 3 full original ALTER/undo/rollback\n'+drop+fixture+alters.replace('.schema --indent\n','')+
            'SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY type,name;\n-- end test 3\n', encoding='utf-8', newline='\n')
        inputs=['test/startup.c','test/atrc.c'];opens=1
        boundary='Entire original Fossil startup schema and cold schema parse. Separately, original atrc runs on the pinned valid docs/links/audit/generated/index/trigger/view fixture, retaining all columns, both integrity checks and rollback. Startup itself has unresolved Fossil views and is not an ALTER input. CLI .schema formatting is omitted. Fresh native startup init/run and generator binaries are retained.'
    else:
        inputs=['test/json/json-generator.tcl','test/json/json-q1.txt','test/json/jsonb-q1.txt'];opens=0
        harness = ROOT/'artifacts/native/m19-testfixture'
        command=[str(executable(harness)),str(SOURCE/inputs[0])];commands.append(command)
        with (folder/'original-population.sql').open('wb') as output:subprocess.run(command,stdout=output,check=True,env=environment(harness))
        with script.open('wb') as output:
            output.write(b'-- begin test 1 original 100000000-byte JSON population\n')
            with (folder/'original-population.sql').open('rb') as source:
                import shutil
                shutil.copyfileobj(source,output)
            output.write(b'-- end test 1\n')
            for index,name in enumerate(inputs[1:],2):
                output.write(f'-- begin test {index} {name}\n'.encode())
                if index==3:output.write(b'DROP TABLE temp.t2;\n')
                text=(SOURCE/name).read_text()
                directives=[line for line in text.splitlines() if line.startswith('.')]
                assert directives==['.mode qbox','.timer on',".param set $label 'q87'"]
                sql='\n'.join(line for line in text.splitlines() if not line.startswith('.'))
                # Preserve the shell's explicit parameter value as expanded SQL.
                assert sql.count('$label')==2
                output.write(sql.replace('$label',"'q87'").encode())
                output.write(f'\nSELECT x FROM temp.t2 ORDER BY rowid;\n-- end test {index}\n'.encode())
        boundary='Unmodified seeded generator runs to its original >=100000000-byte stop, followed by complete JSON and JSONB q1 sources: 25000-element array, five rows, all four indexes and three mutations. CLI rendering/timer/parameter setup maps to q87 bound value; paired SQL random inputs are deterministic and equal. Full final values are compared, not only counts.'
    stages=[line for line in script.read_text().splitlines() if line.startswith('-- begin test ')]
    result=dict(name=kind,inputs=[dict(path=p,sha256=sha(SOURCE/p)) for p in inputs],commands=commands,
        script=script.name,scriptSha256=sha(script),stages=stages,coldOpens=opens,boundary=boundary)
    (folder/'capture.json').write_text(json.dumps(result,indent=2)+'\n', encoding='utf-8', newline='\n');print(json.dumps(result,indent=2))


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('kind',choices=['startup-atrc','json-monitor']);p.add_argument('--output',type=Path,required=True)
    args=p.parse_args();capture(args.kind,args.output.resolve())
