"""Extract every SQL/golden from the original JNI FTS5 API schedules."""
import json
import re
from admission import ROOT, sha

SOURCE='ext/jni/src/org/sqlite/jni/fts5/TesterFts5.java'


def generate():
    path=ROOT/'vendor/sqlite/source'/SOURCE;body=path.read_text()
    literal=r'"(?:\\.|[^"\\])*"'
    expression=literal+r'(?:\s*\+\s*'+literal+r')*'
    pattern=r'do_execsql_test\(db,\s*('+expression+r')(?:\s*,\s*('+literal+r'))?\s*\)'
    schedules=[]
    for number in range(2,7):
        begin=body.index('private static void test'+str(number)+'()')
        end=body.index('private static '+('void test'+str(number+1)+'()' if number<6 else 'synchronized void runTests()'),begin)
        text=body[begin:end];cases=[]
        for match in re.finditer(pattern,text):
            sql=''.join(json.loads(s.group()) for s in re.finditer(literal,match.group(1)))
            expected=json.loads(match.group(2)) if match.group(2) else None
            error=bool(re.search(r'fts5_column(?:size|text|totalsize)\(ft, 2\)',sql))
            cases.append(dict(ordinal=len(cases)+1,line=body[:begin+match.start()].count('\n')+1,
                sql=sql,expected=expected,error=error))
        assert len(cases)==text.count('do_execsql_test(db,'),(number,len(cases),text.count('do_execsql_test(db,'))
        schedules.append(dict(method='test'+str(number),cases=cases))
    return dict(source=SOURCE,sourceSha256=sha(path),schedules=schedules,
        boundary='Exact SQL and Java-rendered original goldens. JNI handles/pointers are replaced by public owned auxiliary contexts. Native result order and all error cases are retained.')


if __name__=='__main__':
    from admission import STATE
    (STATE/'jni-fts.json').write_text(json.dumps(generate(),indent=2)+'\n')
