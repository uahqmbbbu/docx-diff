using DocumentFormat.OpenXml.Packaging;
using DocRefract.Core.Model;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    private sealed partial class ObjectIndex
    {
        private sealed record Sequence(long Value,int Position);
        private readonly Dictionary<(OpenXmlPart,string),Sequence> sequences=new();
        private readonly Dictionary<OpenXmlPart,int[]> headings=new();
        private int position;

        public void UpdateSequences(OpenXmlPart owner,W.Paragraph p,WordInfo? info,ISet<string> warnings)
        {
            position++;
            if (!headings.TryGetValue(owner,out var marks)) headings[owner]=marks=new int[9];
            // A plain paragraph with outlineLvl does not reset a SEQ field in Word.
            var style=Attr(p.ParagraphProperties?.ParagraphStyleId,"val");
            if (styles.TryGetValue(style,out var definition))
            {
                var name=Attr(Child(definition,"name"),"val");
                if (name.Length==9 && name.StartsWith("heading ",StringComparison.OrdinalIgnoreCase) && name[8] is >='1' and <='9')
                    marks[name[8]-'1']=position;
            }
            if (info==null) return;
            for (int i=0;i<info.References.Count;i++)
            {
                var field=info.References[i];
                if (field.Source=="LISTNUM") warnings.Add("LISTNUM 域只比较参数和保存的显示值");
                if (field.Source!="SEQ") continue;
                string? computed=ComputeSequence(owner,marks,field.Key);
                if (computed==null) warnings.Add("部分 SEQ 域使用未支持的参数或格式，未推算序号");
                else info.References[i]=field with {Computed=computed};
            }
        }

        private string? ComputeSequence(OpenXmlPart owner,int[] marks,string code)
        {
            var tokens=code.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length==0 || tokens[0].StartsWith('\\')) return null;
            var key=(owner,tokens[0].Trim('"').ToUpperInvariant());
            var last=sequences.GetValueOrDefault(key);
            bool repeat=false,hidden=false;
            int? reset=null, heading=null;
            string format="decimal";
            for(int i=1;i<tokens.Length;i++)
            {
                switch(tokens[i].ToLowerInvariant())
                {
                    case @"\c": repeat=true; break;
                    case @"\n": break;
                    case @"\h": hidden=true; break;
                    case @"\r" when i+1<tokens.Length && int.TryParse(tokens[i+1],out int start):
                        reset=start; i++; break;
                    case @"\s" when i+1<tokens.Length && int.TryParse(tokens[i+1],out int h) && h is >=1 and <=9:
                        heading=h-1; i++; break;
                    case @"\*" when i+1<tokens.Length:
                        format=tokens[++i] switch {
                            "ROMAN"=>"upperRoman","roman"=>"lowerRoman","ALPHABETIC"=>"upperLetter",
                            "alphabetic"=>"lowerLetter","ARABIC" or "Arabic" or "arabic"=>"decimal",
                            "MERGEFORMAT" or "CHARFORMAT"=>format,_=>"unknown"
                        };
                        break;
                    default: return null;
                }
            }
            if (repeat) return last==null ? null : Format(last.Value,format);
            var value=reset??(last==null || (heading is int k && marks[k]>last.Position) ? 1L : last.Value+1);
            sequences[key]=new(value,position);
            return hidden?"":Format(value,format);
        }
    }
}
