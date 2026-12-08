using System.Text;
namespace PumaDB.Extensions;
internal static class PorterStemmer
{
    internal static byte[] Stem(ReadOnlySpan<byte> input,bool fts4)
    {
        // FTS5's wrapper stems the bytes supplied by its base tokenizer. Case
        // folding belongs to that tokenizer; custom tokenizers may preserve it.
        byte[] bytes=input.ToArray();if(fts4)for(int i=0;i<bytes.Length;i++)if(bytes[i] is >=65 and <=90)bytes[i]+=32;
        if(bytes.Length<3 || fts4 && (bytes.Length>=21 || Array.Exists(bytes,b=>b is <97 or >122)))
        {int half=Array.Exists(bytes,b=>b is >=48 and <=57)?3:10;return fts4 && bytes.Length>half*2?[..bytes.AsSpan(0,half),..bytes.AsSpan(bytes.Length-half)]:bytes;}
        if(bytes.Length>64)return bytes;
        string s=Encoding.Latin1.GetString(bytes);
        bool Cons(int i,string w)=>w[i] switch{'a' or 'e' or 'i' or 'o' or 'u'=>false,'y'=>i==0 || !Cons(i-1,w),_=>true};
        int Measure(string w){int n=0;bool vowel=false;for(int i=0;i<w.Length;i++){bool c=Cons(i,w);if(c && vowel)n++;vowel=!c;}return n;}
        bool Vowel(string w){for(int i=0;i<w.Length;i++)if(!Cons(i,w))return true;return false;}
        bool Cvc(string w)=>w.Length>=3 && Cons(w.Length-1,w) && !Cons(w.Length-2,w) && Cons(w.Length-3,w) && w[^1] is not ('w' or 'x' or 'y');
        bool Replace(string suffix,string replacement,Func<string,bool>? condition=null)
        {if(!s.EndsWith(suffix,StringComparison.Ordinal))return false;string stem=s[..^suffix.Length];if(condition is null || condition(stem))s=stem+replacement;return true;}
        if(!Replace("sses","ss") && !Replace("ies",!fts4 && s.Length==3?"ie":"i") && !s.EndsWith("ss",StringComparison.Ordinal))Replace("s","");
        if(!fts4 && s=="eed")s="e";
        else if(!Replace("eed","ee",w=>Measure(w)>0))
        {
            string before=s;if(!Replace("ing","",Vowel))Replace("ed","",Vowel);
            if(s!=before)
            {if(!Replace("at","ate") && !Replace("bl","ble") && !Replace("iz","ize")){if(s.Length>1 && s[^1]==s[^2] && Cons(s.Length-1,s) && s[^1] is not ('l' or 's' or 'z'))s=s[..^1];else if(Measure(s)==1 && Cvc(s))s+="e";}}
        }
        Replace("y","i",Vowel);
        foreach(var (suffix,replacement) in Step2)if(Replace(suffix,replacement,w=>Measure(w)>0))break;
        foreach(var (suffix,replacement) in Step3)if(Replace(suffix,replacement,w=>Measure(w)>0))break;
        foreach(string suffix in Step4)if(Replace(suffix,"",w=>Measure(w)>1 && (suffix!="ion" || w.Length>0 && w[^1] is 's' or 't')))break;
        Replace("e","",w=>Measure(w)>1 || Measure(w)==1 && !Cvc(w));
        if(s.EndsWith("ll",StringComparison.Ordinal) && Measure(s)>1)s=s[..^1];return Encoding.Latin1.GetBytes(s);
    }
    private static readonly (string,string)[] Step2=[("ational","ate"),("tional","tion"),("enci","ence"),("anci","ance"),("izer","ize"),("logi","log"),("bli","ble"),("alli","al"),("entli","ent"),("eli","e"),("ousli","ous"),("ization","ize"),("ation","ate"),("ator","ate"),("alism","al"),("iveness","ive"),("fulness","ful"),("ousness","ous"),("aliti","al"),("iviti","ive"),("biliti","ble")];
    private static readonly (string,string)[] Step3=[("icate","ic"),("ative",""),("alize","al"),("iciti","ic"),("ical","ic"),("ful",""),("ness","")];
    private static readonly string[] Step4=["al","ance","ence","er","ic","able","ible","ant","ement","ment","ent","ion","ou","ism","ate","iti","ous","ive","ize"];
}
