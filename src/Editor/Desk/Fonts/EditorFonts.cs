using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Platform;
using System.Diagnostics.CodeAnalysis;

namespace AStudio;

// Keep the font private to this editor. Noto Sans contains Latin text, numerals
// and punctuation. Resolve CJK and symbol runs with the Windows fallback fonts.
internal static class EditorFonts {
    internal static readonly FontFamily Family=new("fonts:Studio#Noto Sans, Microsoft YaHei, Segoe UI Symbol, Segoe UI");
    static FontManager? installed;
    internal static void Install(){
        var fonts=FontManager.Current;
        if(ReferenceEquals(installed,fonts))return;
        fonts.AddFontCollection(new NotoCollection());
        installed=fonts;
    }
    sealed class NotoCollection:FontCollectionBase {
        static readonly FontFamily Noto=new("fonts:Studio#Noto Sans");
        public override Uri Key {get;}=new("fonts:Studio");
        public override int Count=>1;
        public override FontFamily this[int index]=>index==0?Noto:throw new ArgumentOutOfRangeException(nameof(index));
        public override IEnumerator<FontFamily> GetEnumerator(){yield return Noto;}
        IGlyphTypeface? regular,strong;
        public override void Initialize(IFontManagerImpl manager){
            IGlyphTypeface Load(FontSimulations style){
                using var file=typeof(EditorFonts).Assembly.GetManifestResourceStream("AStudio.NotoSans-Regular.ttf")
                    ??throw new InvalidDataException("缺少编辑器字体");
                if(!manager.TryCreateGlyphTypeface(file,style,out var font))
                    throw new InvalidDataException("无法加载编辑器字体");
                return font;
            }
            regular=Load(FontSimulations.None);
            strong=Load(FontSimulations.Bold);
        }
        public override bool TryGetGlyphTypeface(string familyName,FontStyle style,FontWeight weight,FontStretch stretch,
            [NotNullWhen(true)]out IGlyphTypeface? glyphTypeface){
            glyphTypeface=string.Equals(familyName,"Noto Sans",StringComparison.OrdinalIgnoreCase)
                ?(weight>=FontWeight.SemiBold?strong:regular):null;
            return glyphTypeface!=null;
        }
    }
}
