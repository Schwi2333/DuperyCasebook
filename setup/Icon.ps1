function New-CasebookIcon([string]$Path) {
    Add-Type -AssemblyName System.Drawing
    $image = [Drawing.Bitmap]::new(128,128)
    $canvas = [Drawing.Graphics]::FromImage($image)
    $canvas.SmoothingMode = 'AntiAlias'
    $ink = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(37,35,32))
    $paper = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(250,244,222))
    $seal = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(159,46,36))
    $pen = [Drawing.Pen]::new($seal,10)
    $buffer = [IO.MemoryStream]::new()
    try {
        $canvas.FillRectangle($ink,7,14,53,32)
        $canvas.FillRectangle($ink,7,26,114,88)
        $canvas.FillRectangle($paper,14,34,100,73)
        $canvas.DrawEllipse($pen,36,44,41,41)
        $canvas.DrawLine($pen,71,79,91,99)
        $image.Save($buffer,[Drawing.Imaging.ImageFormat]::Png)
        $writer = [IO.BinaryWriter]::new([IO.File]::Create($Path))
        try {
            $writer.Write([byte[]]@(0,0,1,0,1,0,128,128,0,0,1,0,32,0))
            $writer.Write([int]$buffer.Length)
            $writer.Write([int]22)
            $writer.Write($buffer.ToArray())
        } finally { $writer.Dispose() }
    } finally {
        foreach ($item in @($pen,$ink,$paper,$seal,$canvas,$image,$buffer)) { $item.Dispose() }
    }
}
