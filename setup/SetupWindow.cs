using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DuperyCasebook
{
    internal sealed class SetupWindow : Form
    {
        static readonly Color Ink=Color.FromArgb(38,36,33), Paper=Color.FromArgb(248,246,239);
        static readonly Color Accent=Color.FromArgb(151,48,40), Gray=Color.FromArgb(90,87,81);
        readonly ComboBox folders;
        readonly Button install, uninstall;
        readonly Label state, help, folderLabel;
        bool loading;
        string Selected => folders.SelectedItem as string;

        public SetupWindow()
        {
            Text="侦探杀 · 案卷安装器";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font=new Font("Microsoft YaHei UI",10,FontStyle.Regular,GraphicsUnit.Point);
            BackColor=Paper;
            ForeColor=Ink;
            AutoScaleDimensions=new SizeF(96f,96f);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(602,396);
            StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            var band=new Panel {Bounds=new Rectangle(0,0,602,7),BackColor=Accent};
            Controls.Add(band);
            Caption("侦探杀 · 案卷",26,19,320,49,20,Ink,true);
            Caption("非官方 Mod   /   v"+Package.Version,348,29,224,31,10,Gray,false,true);
            Caption("Steam  "+Package.Game+"    ·    Build "+Package.Build,29,68,450,25,10,Gray);
            Rule(103);
            Caption("游戏目录",29,115,150,28,10,Ink,true);
            ActionButton("重新查找",455,111,117,33,false,()=>Discover());
            folderLabel=Caption("",30,150,434,34,10,Ink);
            folderLabel.BackColor=Color.White;
            folderLabel.Padding=new Padding(6,0,6,0);
            folders=new ComboBox {Bounds=new Rectangle(30,154,434,32),DropDownStyle=ComboBoxStyle.DropDownList,
                BackColor=Color.White,ForeColor=Ink,AccessibleName="游戏目录",DropDownWidth=558};
            folders.SelectedIndexChanged+=(_,__)=>{ if (!loading) ShowStatus(); };
            Controls.Add(folders);
            ActionButton("浏览…",475,150,97,34,false,Browse);
            state=Caption("",29,200,540,29,12,Accent,true);
            help=Caption("",29,232,540,48,10,Gray);
            install=ActionButton("安装案卷",30,291,339,48,true,()=>Execute(true));
            uninstall=ActionButton("卸载并恢复原版",381,291,191,48,false,()=>Execute(false));
            Caption("安装前请退出游戏。卸载会保留游戏存档和案卷记录。",29,347,545,34,9,Gray);
            Discover();
        }

        void Rule(int y) => Controls.Add(new Panel {Bounds=new Rectangle(30,y,542,1),BackColor=Color.FromArgb(178,172,160)});
        Label Caption(string title,int x,int y,int w,int h,float size,Color color,bool bold=false,bool right=false)
        {
            var label=new Label { Text=title,Bounds=new Rectangle(x,y,w,h),AutoEllipsis=true,UseMnemonic=false,
                ForeColor=color,Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular),
                TextAlign=right?ContentAlignment.MiddleRight:ContentAlignment.MiddleLeft };
            Controls.Add(label);
            return label;
        }
        Button ActionButton(string title,int x,int y,int w,int h,bool primary,Action run)
        {
            var button=new Button {Text=title,Bounds=new Rectangle(x,y,w,h),Cursor=Cursors.Hand,
                FlatStyle=FlatStyle.Flat,BackColor=primary?Ink:Color.FromArgb(233,229,219),
                ForeColor=primary?Color.White:Ink,UseVisualStyleBackColor=false};
            button.FlatAppearance.BorderSize=0;
            button.Click+=(_,__)=>run();
            Controls.Add(button);
            return button;
        }
        void Discover()
        {
            loading=true;
            folders.Items.Clear();
            try
            {
                foreach (string path in Steam.Find()) folders.Items.Add(path);
                if (folders.Items.Count==1) folders.SelectedIndex=0;
            }
            finally { loading=false; }
            ShowStatus();
        }
        void Browse()
        {
            using var dlg=new OpenFileDialog {Title="选择游戏目录中的 Dupery.exe",
                Filter="侦探杀 (Dupery.exe)|Dupery.exe",FileName="Dupery.exe",CheckFileExists=true,
                InitialDirectory=Selected??"",RestoreDirectory=true};
            if (dlg.ShowDialog(this)!=DialogResult.OK) return;
            var dir=Path.GetDirectoryName(dlg.FileName);
            if (!folders.Items.Contains(dir)) folders.Items.Add(dir);
            folders.SelectedItem=dir;
            ShowStatus();
        }

        void ShowStatus()
        {
            folders.Visible=folders.Items.Count>1;
            folderLabel.Visible=folders.Items.Count<=1;
            folderLabel.Text=Selected??"请选择游戏目录";
            install.Enabled=uninstall.Enabled=false;
            install.BackColor=Color.FromArgb(228,226,218);
            install.Text="安装案卷";
            state.ForeColor=Accent;
            if (Selected==null)
            {
                state.Text=folders.Items.Count>1?"发现多个副本":"未找到游戏";
                help.Text=folders.Items.Count>1?"请选择要管理的游戏目录。":"点击「浏览」，选择 Steam 游戏目录中的 Dupery.exe。";
                return;
            }
            try
            {
                var status=new Package(Selected);
                state.Text=status.State;
                state.ForeColor=status.Installed?Color.FromArgb(37,101,72):Accent;
                help.Text=status.Detail;
                install.Enabled=!status.Installed;
                if (install.Enabled) install.BackColor=Ink;
                install.Text=status.Installed?"已安装":status.Repair?"更新或修复":"安装案卷";
                uninstall.Enabled=status.Removable;
            }
            catch(Exception e)
            {
                state.Text="暂不可操作";
                help.Text=Program.Error(e);
            }
        }
        void Execute(bool add)
        {
            try
            {
                UseWaitCursor=true;
                install.Enabled=uninstall.Enabled=false;
                string message=Package.Run(Selected,add);
                ShowStatus();
                help.Text=message;
            }
            catch (Exception e)
            {
                ShowStatus();
                MessageBox.Show(this,Program.Error(e),"案卷安装器",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally { UseWaitCursor=false; }
        }
    }
}
