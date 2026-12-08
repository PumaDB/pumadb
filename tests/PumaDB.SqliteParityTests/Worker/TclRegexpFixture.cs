using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private sealed record RegexAux(string Pattern, Regex Matcher);
    private int _regexCreated, _regexDestroyed, _regexReused;

    private void RegisterRegexpFixture(string name)
    {
        Register("regexp", RegexOptions.CultureInvariant);
        Register("regexpi", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        void Register(string function, RegexOptions options)
        {
            _callbacks[(name,function,2)] = _databases[name].RegisterScalar(function,2,(context,args)=>
            {
                if(args[0].Type==StorageClass.Null || args[1].Type==StorageClass.Null){context.SetNull();return;}
                string pattern=args[0].GetText();
                // regexp.c rejects this malformed class. The matcher is only a
                // fixture; retain its original error to exercise SQL propagation.
                int characterClass = -1;
                for (int i = 0; i < pattern.Length; i++)
                {
                    if (pattern[i] == '\\') { i++; continue; }
                    if (pattern[i] == '[') characterClass = i;
                    else if (pattern[i] == ']') characterClass = -1;
                    else if (pattern[i] == '-' && characterClass >= 0 && i > characterClass + 1 &&
                             i + 1 < pattern.Length && pattern[i + 1] == ']')
                        throw new EngineException(ResultCode.Error, "unclosed '['");
                }
                var cached=context.GetAuxData<RegexAux>(0);
                if(cached is not null)
                {
                    if(cached.Pattern!=pattern)throw new EngineException(ResultCode.Error,"REGEXP auxdata retained a different trigger argument");
                    _regexReused++;
                }
                else
                {
                    cached=new(pattern,new Regex(pattern,options,TimeSpan.FromSeconds(1)));
                    _regexCreated++;
                    context.SetAuxData(0,cached,_=>_regexDestroyed++);
                }
                context.SetResult(cached.Matcher.IsMatch(args[1].GetText())?1L:0L);
            },FunctionFlags.Deterministic|FunctionFlags.Innocuous);
        }
    }
}
