namespace Facet;
internal static class SampleIcons
{
    internal static FrameworkElement Draw(string id,string colour){
        const string jewel="M6,4 H18 L22,10 12,21 2,10 Z M2,10 H22 M6,4 L9,10 12,21 15,10 18,4 M9,10 L12,4 15,10";
        string path=id switch{
            "high-bow"=>"M4,4 Q20,4 20,20 L4,4 M3,21 L21,3 M16,3 H21 V8 M4,17 L4,20 7,20",
            "campaign"=>"M8,3 H16 L15,12 20,14 Q22,15 21,19 H3 V15 L6,12 M3,17 H21 M2,6 H11 M4,9 H10",
            "radius"=>"M12,2 A10,10 0 1,1 11.99,2 Z M12,6 L17,11 12,18 7,11 Z M7,11 H17 M12,2 V4 M12,20 V22",
            "armour"=>"M8,3 Q12,9 16,3 L21,5 19,11 18,10 17,17 18,21 6,21 7,17 6,10 5,11 3,5 Z M6,10 L12,13 18,10 M12,13 V17 M7,17 H17",
            "unique"=>"M3,13 L4,9 Q4,4 12,3 Q20,4 20,10 L21,13 19,19 15,21 15,14 19,12 12,13 5,12 9,14 9,21 5,19 Z M12,3 V10",
            "base82"=>"M7,3 H16 L15,12 20,14 Q22,15 21,19 H3 V15 L6,12 Z M7,6 H15 M7,9 H15 M3,17 H21",
            "rune"=>"M12,2 L21,7 V17 L12,22 3,17 V7 Z M14,6 L9,12 15,12 10,18",
            "split-jewel"=>"M6,4 H18 L22,10 12,21 2,10 Z M12,4 L9,10 14,12 12,21 M2,10 H9 M14,12 L22,10",
            "low-jewel"=>"M6,4 H18 L22,10 12,21 2,10 Z M2,10 H22 M9,14 H15",
            _=>jewel
        };
        var shape=new System.Windows.Shapes.Path{
            Data=Geometry.Parse(path),Stroke=Paint(colour),StrokeThickness=1.55,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        var cv=new Canvas{Width=24,Height=24};cv.Children.Add(shape);
        return new Viewbox{Child=cv,Width=21,Height=21};
    }
}
