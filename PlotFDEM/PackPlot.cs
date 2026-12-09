using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.IO;
using System.Globalization;
using System.Drawing.Drawing2D;
using Animation;
using FDEMPackingViewer;

namespace PlotFDEM
{
    public partial class PackPlot : Form
    {
        protected List<SimpleFiber> lFibers;
        protected SimpleBoundary boundary;
        public string fileName;
        protected StreamReader dataRead;
        protected float scaleFactor = 1f;
        protected float translateX = 0f;
        protected float translateY = 0f;
        protected float LowerLimit;
        protected float LeftLimit;
        protected float UpperLimit;
        protected float RightLimit;
        protected Color boundaryColor = Color.Red;

        private PackingView? sharedViewer;
        private PackingBounds? plotCell;
        private int? primaryFiberCount;

        public PackPlot() : this(useSharedViewer: true)
        {
        }

        internal PackPlot(string packingPath) : this(useSharedViewer: true, packingPath)
        {
        }

        protected PackPlot(bool useSharedViewer, string? packingPath = null)
        {
            bool openWindow = packingPath == null;
            if (packingPath == null)
            {
                using var picker = new OpenFileDialog
                {
                    Title = "Select File to Plot",
                    Filter = "CSV Files (*.csv)|*.csv",
                    RestoreDirectory = true
                };
                if (picker.ShowDialog() != DialogResult.OK)
                {
                    Dispose();
                    return;
                }
                packingPath = picker.FileName;
            }

            fileName = Path.GetFileNameWithoutExtension(packingPath);
            ReadFile(packingPath);
            InitializeComponent();

            if (useSharedViewer)
            {
                sharedViewer = new PackingView { Dock = DockStyle.Fill };
                packingPanel.Controls.Add(sharedViewer);
                UpdateSharedViewer();
            }
            else
            {
                packingPanel.Paint += packingPanelPaint;
                packingPanel.MouseWheel += packingPanelMouseWheelScroll;
                packingPanel.MouseClick += packingPanelMouseClick;
                packingPanel.MouseEnter += PackingPanelMouseEnter;

                LowerLimit = boundary.Corners[0].Y;
                UpperLimit = boundary.Corners[2].Y;
                LeftLimit = boundary.Corners[0].X;
                RightLimit = boundary.Corners[2].X;
                PanelMethods.ZoomToFit(packingPanel, ref scaleFactor, ref translateX, ref translateY,
                    LeftLimit, LowerLimit, RightLimit, UpperLimit);
            }

            if (openWindow)
            {
                Show();
                Focus();
            }
        }

        private void UpdateSharedViewer()
        {
            if (sharedViewer == null)
                return;

            var circles = lFibers.Select(fiber => new PackingCircle(fiber.Position[0], fiber.Position[1], fiber.Radius))
                .ToArray();

            // The generator writes primary fibers first, then the periodic copies.
            if (primaryFiberCount is int count)
            {
                for (int i = count; i < circles.Length; i++)
                    circles[i] = circles[i] with { IsProjected = true };
            }
            else if (plotCell is { Width: > 0, Height: > 0 } bounds)
            {
                PackingCircle[] primary = circles.Where(bounds.ContainsCenter).ToArray();
                for (int i = 0; i < circles.Length; i++)
                {
                    PackingCircle circle = circles[i];
                    if (bounds.ContainsCenter(circle))
                        continue;

                    double y = WrapOutside(circle.Y, bounds.Y, bounds.Width);
                    double z = WrapOutside(circle.Z, bounds.Z, bounds.Height);
                    bool matches = primary.Any(fiber => fiber.Radius == circle.Radius &&
                        Math.Abs(fiber.Y - y) < bounds.Width * 1e-6 &&
                        Math.Abs(fiber.Z - z) < bounds.Height * 1e-6);
                    circles[i] = circle with { IsProjected = matches };
                }
            }

            sharedViewer.SetPacking(plotCell, circles);
        }

        private static double WrapOutside(double position, double start, double length)
        {
            double relative = position - start;
            if (relative >= 0 && relative <= length)
                return position;

            double remainder = relative % length;
            return start + (remainder < 0 ? remainder + length : remainder);
        }

        public virtual void ReadFile(string sFileName)
        {

            #region initiation stuff
            lFibers = new List<SimpleFiber>();
            plotCell = null;
            primaryFiberCount = null;

            dataRead = new StreamReader(sFileName);

            string tempLine = dataRead.ReadLine(); ; //Get through first line of labels
            string[] temp;
            int nEndFlag = 0;
            int counter = 0;
            char[] charsToTrim = { ',', '.', ' ' };

            #endregion

            while (nEndFlag == 0 && !dataRead.EndOfStream)
            {

                #region store line in temp
                tempLine = dataRead.ReadLine();
                tempLine = tempLine.Replace(" ", ""); //Get rid of empty spaces

                tempLine = tempLine.TrimEnd(charsToTrim);
                temp = tempLine.Split(',');
                #endregion

                if (temp.Length > 1)
                {
                    lFibers.Add(new SimpleFiber(counter, Convert.ToDouble(temp[0]), Convert.ToDouble(temp[1]), Convert.ToDouble(temp[2])));
                    counter++;
                }
                else
                {
                    nEndFlag = 1;
                }
            }
            //Read the border if there is one
            try
            {
                tempLine = dataRead.ReadLine();
                tempLine = dataRead.ReadLine();
                tempLine = tempLine.Replace(" ", ""); //Get rid of empty spaces
                tempLine = tempLine.TrimEnd(charsToTrim);
                temp = tempLine.Split(',');

                if (temp.Length > 1)
                {
                    boundary = new SimpleBoundary(Convert.ToDouble(temp[0]), Convert.ToDouble(temp[1]), Convert.ToDouble(temp[2]),
                    Convert.ToDouble(temp[3]), Convert.ToDouble(temp[4]), Convert.ToDouble(temp[5]));
                    plotCell = new PackingBounds(Convert.ToDouble(temp[1]), Convert.ToDouble(temp[2]),
                        Convert.ToDouble(temp[4]), Convert.ToDouble(temp[5]));
                }
            }
            catch (Exception)
            {
                //create a ficticious boundary.....
                double miny, minz, maxy, maxz;
                miny = maxy = lFibers[0].Position[0];
                minz = maxz = lFibers[0].Position[1];
                foreach (SimpleFiber fiber in lFibers)
                {
                    miny = fiber.Position[0] < miny ? fiber.Position[0] : miny;
                    minz = fiber.Position[1] < minz ? fiber.Position[1] : minz;
                    maxy = fiber.Position[0] > maxy ? fiber.Position[0] : maxy;
                    maxz = fiber.Position[1] > maxz ? fiber.Position[1] : maxz;
                }
                boundary = new SimpleBoundary(0.0, miny, minz, 1.0, (maxy - miny), (maxz - minz));
                boundaryColor = Color.White;
            }
            
            

            while (dataRead.ReadLine() is { } footer)
            {
                if (footer.Trim() == "*Primary Fiber Count" &&
                    int.TryParse(dataRead.ReadLine(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) &&
                    count > 0 && count <= lFibers.Count)
                {
                    primaryFiberCount = count;
                    break;
                }
            }

            dataRead.Close();
            UpdateSharedViewer();
        }

        void packingPanelPaint(object sender, PaintEventArgs e)
        {
            Bitmap bmp = new Bitmap(packingPanel.Width, packingPanel.Height
                                    , System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            Graphics graphic = Graphics.FromImage(bmp);
            graphic.Clear(System.Drawing.Color.White);

            //Graphics gscreen = e.Graphics;

            //Now, transform the axis from local instance to window axis
            Matrix myTransform = new Matrix(1f, 0f, 0f, -1f, 0f, 0f); //reflection
            myTransform.Scale(scaleFactor, scaleFactor, MatrixOrder.Append);
            myTransform.Translate(translateX, translateY, MatrixOrder.Append);

            //Now, make a container to apply the transfrom to the container only
            GraphicsContainer transformContainer = graphic.BeginContainer();
            graphic.Transform = myTransform;

            Draw(graphic);

            //close the container
            graphic.EndContainer(transformContainer);

            //gscreen.InterpolationMode = InterpolationMode.HighQualityBicubic;


            Graphics gscreen = e.Graphics;
            gscreen.DrawImage(bmp, new PointF(0f, 0f));
            graphic.Dispose();
            bmp.Dispose();
        }

        void packingPanelMouseWheelScroll(object sender, MouseEventArgs e)
        {

            float factor = 0.95F;

            //Zoom to the mouse location
            if (e.Delta > 0)
            {
                factor = 1.05F;
            }

            PanelMethods.ZoomToPoint((PointF)e.Location, factor, ref scaleFactor,
                                     ref translateX, ref translateY);
            packingPanel.Invalidate();
        }

        void packingPanelMouseClick(object sender, MouseEventArgs e)
        {

            PanelMethods.ZoomToFit(packingPanel, ref scaleFactor, ref translateX, ref translateY, LeftLimit, LowerLimit, RightLimit, UpperLimit);
            packingPanel.Invalidate();
        }

        void PackingPanelMouseEnter(object sender, EventArgs e)
        {
            packingPanel.Focus();
        }

        public virtual void Draw(Graphics graphic)
        {

            //Color the background
            //graphic.Clear( Color.FromArgb(230,47,214,63));

            //draw the fibers
            foreach (SimpleFiber fi in lFibers)
            {
                fi.Draw(graphic, Color.FromArgb(150, 80, 90, 90));//dark grey//240,240,240)); //Color.DodgerBlue); //Add transform???
            }
            if (boundary != null)
            {
                boundary.Draw(graphic, boundaryColor); //Add transform???
            }
        }

        private void contextMenuStrip1_ItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            if (e.ClickedItem.Text == "Copy")
            {
                Bitmap bm = new Bitmap(packingPanel.Width, packingPanel.Height
                                   , System.Drawing.Imaging.PixelFormat.Format32bppRgb);

                packingPanel.DrawToBitmap(bm, new Rectangle(0, 0, packingPanel.Width, packingPanel.Height));
                Graphics graphics = Graphics.FromImage(bm);
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                Clipboard.SetImage(bm);
                graphics.Flush();

            }
        }
    }
    public class SimpleFiber
    {

        public double[] Position;
        public double Radius { get; }
        public int fiberIndex;


        public SimpleFiber(int fiberIndex, double x, double y, double r)
        {
            this.fiberIndex = fiberIndex;
            Position = new double[2] { x, y };
            Radius = r;
        }
        
        public void DrawFiberNumbers(Graphics graphic, Color color)
        {
            //Now, transform the axis from local instance to window axis
            Matrix myTransform = new Matrix(1f, 0f, 0f, -1f, 0f, 0f); //reflection

            //Now, make a container to apply the transfrom to the container only
            GraphicsContainer transformContainer = graphic.BeginContainer();
            graphic.Transform = myTransform;

            SolidBrush brush = new SolidBrush(color);
            Font font = new Font(new FontFamily("Arial"), (int)(Radius / 2.0));
            graphic.DrawString(fiberIndex.ToString(), font, brush, (float)(Position[0] - Radius / 4.0), -(float)(Position[1] + Radius / 4.0));
            brush.Dispose();

            //close the container because it's awesome.)
            graphic.EndContainer(transformContainer);
        }

        public void Draw(Graphics graphic, Color objectColor)
        {
            graphic.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphic.SmoothingMode = SmoothingMode.AntiAlias;

            SolidBrush fiberBrush = new SolidBrush(objectColor);
            graphic.FillEllipse(fiberBrush, (float)(Position[0] - Radius), (float)(Position[1] - Radius), (float)(2.0 * Radius), (float)(2.0 * Radius));

            #region Print out the fiber numbers
            //Now, transform the axis from local instance to window axis
            Matrix myTransform = new Matrix(1f, 0f, 0f, -1f, 0f, 0f); //reflection

                //Now, make a container to apply the transfrom to the container only
                GraphicsContainer transformContainer = graphic.BeginContainer();
                graphic.Transform = myTransform;

                SolidBrush brush = new SolidBrush(Color.Black);
            int textSize = (int)(Radius / 2.0) > 0 ? (int)(Radius / 2.0) : 1;
            Font font = new Font(new FontFamily("Arial"), textSize);
                graphic.DrawString(fiberIndex.ToString(), font, brush, (float)(Position[0] - Radius / 4.0), -(float)(Position[1] + Radius / 4.0));
                brush.Dispose();

                //close the container because it's awesome.)
                graphic.EndContainer(transformContainer);
            #endregion

            fiberBrush.Dispose();
        }

    }

    public class SimpleBoundary
    {

        public PointF[] Corners;

        public SimpleBoundary(double x, double y, double z, double lx, double ly, double lz)
        {
            Corners = new PointF[4];
            Corners[0] = new PointF( (float)y, (float)z);
            Corners[1] = new PointF((float)(y + ly), (float)(z));
            Corners[2] = new PointF((float)(y + ly), (float)(z + lz));
            Corners[3] = new PointF((float)(y), (float)(z + lz));
        }

        public void Draw(Graphics graphic, Color objectColor)
        {
            graphic.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphic.SmoothingMode = SmoothingMode.AntiAlias;

            Pen cellWallBrush = new Pen(objectColor, 0.3f);
            cellWallBrush.DashStyle = DashStyle.Dot;
            cellWallBrush.DashOffset = 40;

            graphic.DrawPolygon(cellWallBrush, Corners);
            cellWallBrush.Dispose();
        }
    }

}
