using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AllStarPdf
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Canvas = Color.FromArgb(239, 244, 245);
        private static readonly Color Ink = Color.FromArgb(21, 44, 50);
        private static readonly Color Muted = Color.FromArgb(76, 100, 104);
        private static readonly Color Border = Color.FromArgb(216, 228, 228);
        private static readonly Color Rail = Color.FromArgb(22, 49, 54);
        private static readonly Color RailText = Color.FromArgb(218, 235, 233);
        private static readonly Color Accent = Color.FromArgb(0, 105, 93);

        private static readonly Operation[] Operations =
        {
            new Operation(ActionKind.Merge, "Organizar", "Unir PDF",
                "Combina varios documentos en el orden de la lista.", "unido", multiple: true),
            new Operation(ActionKind.Split, "Organizar", "Dividir PDF",
                "Guarda cada página o grupo de páginas en un PDF independiente.", null, InputKind.SplitRanges),
            new Operation(ActionKind.Extract, "Organizar", "Extraer páginas",
                "Guarda las páginas que indiques en un documento nuevo.", "extraido", InputKind.Range),
            new Operation(ActionKind.Remove, "Organizar", "Eliminar páginas",
                "Crea una copia sin las páginas que selecciones.", "recortado", InputKind.Range),
            new Operation(ActionKind.Reorder, "Organizar", "Reordenar páginas",
                "Indica todas las páginas en el orden en que quieras guardarlas.", "ordenado", InputKind.Range),
            new Operation(ActionKind.Rotate, "Organizar", "Rotar PDF",
                "Gira todas las páginas de los documentos seleccionados.", null, InputKind.Angle, multiple: true),
            new Operation(ActionKind.Crop, "Organizar", "Recortar PDF",
                "Ajusta los márgenes visibles de todas las páginas.", "recortado", InputKind.Margins),
            new Operation(ActionKind.Compare, "Organizar", "Comparar PDF",
                "Compara dos PDF en el orden de la lista y resalta diferencias visibles.", "comparacion", multiple: true),

            new Operation(ActionKind.Compress, "Optimizar", "Comprimir PDF",
                "Reduce el tamaño del PDF con el nivel de compresión que elijas.", "comprimido", InputKind.Compression),
            new Operation(ActionKind.Repair, "Optimizar", "Reparar PDF",
                "Intenta reconstruir la estructura de un PDF dañado y guarda el resultado si se puede abrir.", "reparado"),
            new Operation(ActionKind.Ocr, "Optimizar", "OCR de PDF",
                "Agrega texto seleccionable a las páginas escaneadas en español o inglés.", "ocr", InputKind.OcrLanguage),

            new Operation(ActionKind.FromImages, "Convertir a PDF", "Imágenes a PDF",
                "Coloca cada imagen JPG o PNG en una página, según el orden de la lista.", "imagenes", multiple: true, sourceKind: SourceKind.Image),
            new Operation(ActionKind.FromOffice, "Convertir a PDF", "Office a PDF",
                "Convierte un documento, una hoja de cálculo o una presentación con LibreOffice.", "convertido", sourceKind: SourceKind.Office),
            new Operation(ActionKind.FromHtml, "Convertir a PDF", "HTML a PDF",
                "Convierte un archivo HTML local con LibreOffice.", "convertido", sourceKind: SourceKind.Html),
            new Operation(ActionKind.FromWeb, "Convertir a PDF", "Página web a PDF",
                "Abre la dirección con Edge o Chrome y guarda la página impresa en PDF.", "web", InputKind.WebAddress, sourceKind: SourceKind.Web),

            new Operation(ActionKind.ToJpeg, "Exportar desde PDF", "PDF a JPG",
                "Guarda cada página del documento como una imagen JPG.", null),
            new Operation(ActionKind.ExtractImages, "Exportar desde PDF", "Extraer imágenes",
                "Guarda las imágenes incrustadas en las páginas como archivos PNG.", null),
            new Operation(ActionKind.ToWord, "Exportar desde PDF", "PDF a Word",
                "Extrae texto seleccionable a un DOCX editable, con un salto por cada página.", "texto", outputExtension: ".docx"),
            new Operation(ActionKind.ToExcel, "Exportar desde PDF", "PDF a Excel",
                "Extrae el texto de tablas simples a celdas editables en un XLSX.", "tabla", outputExtension: ".xlsx"),
            new Operation(ActionKind.ToPowerPoint, "Exportar desde PDF", "PDF a PowerPoint",
                "Guarda cada página como una imagen dentro de una diapositiva PPTX.", "diapositivas", outputExtension: ".pptx"),
            new Operation(ActionKind.ToMarkdown, "Exportar desde PDF", "PDF a Markdown",
                "Exporta el texto seleccionable en un archivo Markdown organizado por páginas.", "texto", outputExtension: ".md"),
            new Operation(ActionKind.Summary, "Exportar desde PDF", "Resumir PDF",
                "Selecciona frases del documento y señala la página de origen.", "resumen", outputExtension: ".txt"),
            new Operation(ActionKind.ToArchive, "Exportar desde PDF", "PDF a PDF/A",
                "Convierte un PDF a PDF/A-2b para archivo mediante Ghostscript.", "archivo"),

            new Operation(ActionKind.AddText, "Editar y marcar", "Añadir texto",
                "Agrega texto nuevo en una posición de la página que elijas.", "editado", InputKind.PositionedText),
            new Operation(ActionKind.FillForm, "Editar y marcar", "Rellenar formulario",
                "Introduce valores en campos de texto y casillas de un formulario PDF existente.", "formulario", InputKind.Fields),
            new Operation(ActionKind.Watermark, "Editar y marcar", "Marca de agua",
                "Añade una marca de agua de texto en todas las páginas.", "marca", InputKind.Watermark),
            new Operation(ActionKind.Number, "Editar y marcar", "Numerar páginas",
                "Añade un número en la parte inferior de cada página.", "numerado"),

            new Operation(ActionKind.Protect, "Seguridad y firmas", "Proteger PDF",
                "Cifra el documento con una contraseña de apertura.", "protegido", InputKind.Password),
            new Operation(ActionKind.Unlock, "Seguridad y firmas", "Desbloquear PDF",
                "Crea una copia sin protección usando la contraseña de propietario.", "desbloqueado", InputKind.Password),
            new Operation(ActionKind.Redact, "Seguridad y firmas", "Censurar PDF",
                "Elimina el contenido de las zonas seleccionadas. La copia queda como páginas de imagen.", "censurado", InputKind.Redaction),
            new Operation(ActionKind.StampSignature, "Seguridad y firmas", "Firma manuscrita",
                "Añade una imagen de tu firma en la parte inferior de la última página.", "firma-visual"),
            new Operation(ActionKind.Sign, "Seguridad y firmas", "Firma con certificado",
                "Firma el PDF localmente con un certificado PFX o P12 y su clave privada.", "firmado", InputKind.CertificatePassword),

            new Operation(ActionKind.Workflow, "Automatizar", "Flujos de trabajo",
                "Encadena pasos locales y guarda la configuración para volver a usarla.", "procesado", InputKind.Workflow)
        };

        private readonly Dictionary<Operation, Button> operationButtons = new Dictionary<Operation, Button>();
        private readonly SemaphoreSlim engineGate = new SemaphoreSlim(1, 1);
        private readonly Label titleLabel, descriptionLabel, fileCountLabel, fileHintLabel, optionLabel;
        private readonly Label optionHintLabel, previewLabel, previewMessage, statusLabel;
        private readonly ListView fileList;
        private readonly PictureBox preview;
        private readonly TableLayoutPanel workspace;
        private readonly TableLayoutPanel fileBody;
        private readonly Panel optionsPanel;
        private readonly TextBox optionText;
        private readonly ComboBox choiceList;
        private readonly TableLayoutPanel optionLayout;
        private readonly FlowLayoutPanel workflowButtons;
        private readonly Button addButton, removeButton, moveUpButton, moveDownButton;
        private readonly Button previousButton, nextButton, runButton, resultButton;
        private readonly ProgressBar progress;

        private Operation operation = null!;
        private string? previewSource;
        private string? resultPath;
        private int previewVersion;
        private int pageIndex, pageCount;
        private bool processing, updatingFiles;
        private Point? redactionStart;
        private Point redactionEnd;

        public MainForm(string[]? initialFiles = null)
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            Font = new Font("Segoe UI", 9.5f);
            Text = "All-Star PDF";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1000, 655);
            MinimumSize = new Size(800, 545);
            BackColor = Canvas;
            ForeColor = Ink;
            AllowDrop = true;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 226));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.Controls.Add(BuildRail(), 0, 0);
            Controls.Add(root);

            workspace = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
                Padding = new Padding(22, 18, 22, 14), Margin = Padding.Empty
            };
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 89));
            workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 87));
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 98));
            root.Controls.Add(workspace, 1, 0);

            titleLabel = Caption("", 27, Ink, FontStyle.Bold);
            titleLabel.Dock = DockStyle.Top;
            titleLabel.Height = 48;
            descriptionLabel = Caption("", 10.5f, Muted);
            descriptionLabel.Dock = DockStyle.Fill;
            descriptionLabel.TextAlign = ContentAlignment.TopLeft;
            descriptionLabel.Padding = new Padding(2, 2, 0, 0);
            var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            header.Controls.Add(descriptionLabel);
            header.Controls.Add(titleLabel);
            workspace.Controls.Add(header, 0, 0);

            fileBody = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            fileBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            fileBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            workspace.Controls.Add(fileBody, 0, 1);

            var fileCard = Card(new Padding(0, 0, 10, 0));
            fileBody.Controls.Add(fileCard, 0, 0);
            var fileLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
            fileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            fileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            fileLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            fileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            fileCard.Controls.Add(fileLayout);

            var fileHeading = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var filesTitle = Caption("Archivos de entrada", 12, Ink, FontStyle.Bold);
            filesTitle.Dock = DockStyle.Fill;
            fileCountLabel = Caption("", 9, Muted);
            fileCountLabel.Dock = DockStyle.Right;
            fileCountLabel.Width = 78;
            fileCountLabel.TextAlign = ContentAlignment.MiddleRight;
            fileHeading.Controls.Add(filesTitle);
            fileHeading.Controls.Add(fileCountLabel);
            fileLayout.Controls.Add(fileHeading, 0, 0);

            fileHintLabel = Caption("", 9, Muted);
            fileHintLabel.Dock = DockStyle.Fill;
            fileHintLabel.TextAlign = ContentAlignment.TopLeft;
            fileLayout.Controls.Add(fileHintLabel, 0, 1);

            fileList = new ListView
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, View = View.Details,
                FullRowSelect = true, HideSelection = false, MultiSelect = false, ShowItemToolTips = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, AllowDrop = true, AccessibleName = "Archivos de entrada",
                BorderStyle = BorderStyle.FixedSingle
            };
            fileList.Columns.Add("Archivo", 166);
            fileList.Columns.Add("Tamaño", 83, HorizontalAlignment.Right);
            fileList.Resize += (sender, args) => ResizeFileColumns();
            fileList.SelectedIndexChanged += (sender, args) => OnFileSelectionChanged();
            fileList.KeyDown += FileListKeyDown;
            fileLayout.Controls.Add(fileList, 0, 2);

            var fileActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 9, 0, 0)
            };
            addButton = ActionButton("Añadir…", 77);
            removeButton = ActionButton("Quitar", 57);
            moveUpButton = ActionButton("Subir", 52);
            moveDownButton = ActionButton("Bajar", 52);
            addButton.Click += (sender, args) => ChooseFiles();
            removeButton.Click += (sender, args) => RemoveSelectedFile();
            moveUpButton.Click += (sender, args) => MoveSelectedFile(-1);
            moveDownButton.Click += (sender, args) => MoveSelectedFile(1);
            fileActions.Controls.AddRange(new Control[] { addButton, removeButton, moveUpButton, moveDownButton });
            fileLayout.Controls.Add(fileActions, 0, 3);

            var previewCard = Card(Padding.Empty);
            fileBody.Controls.Add(previewCard, 1, 0);
            var previewLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
            previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            previewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            previewCard.Controls.Add(previewLayout);

            var previewTitle = Caption("Vista previa", 12, Ink, FontStyle.Bold);
            previewTitle.Dock = DockStyle.Fill;
            previewLayout.Controls.Add(previewTitle, 0, 0);
            var previewCanvas = new Panel { Dock = DockStyle.Fill, BackColor = Canvas, Margin = Padding.Empty, Padding = new Padding(8) };
            preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Vista previa del archivo" };
            preview.MouseDown += StartRedaction;
            preview.MouseMove += MoveRedaction;
            preview.MouseUp += FinishRedaction;
            preview.Paint += DrawRedactions;
            previewMessage = Caption("Selecciona un archivo.", 9.5f, Muted);
            previewMessage.Dock = DockStyle.Fill;
            previewMessage.TextAlign = ContentAlignment.MiddleCenter;
            previewCanvas.Controls.Add(preview);
            previewCanvas.Controls.Add(previewMessage);
            previewLayout.Controls.Add(previewCanvas, 0, 1);

            var previewControls = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
                Padding = new Padding(0, 9, 0, 0), Margin = Padding.Empty
            };
            previewControls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            previewControls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            previewControls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            previousButton = ActionButton("‹", 36);
            previousButton.AccessibleName = "Página anterior";
            previousButton.Margin = Padding.Empty;
            previousButton.Click += (sender, args) => ChangePreviewPage(-1);
            nextButton = ActionButton("›", 36);
            nextButton.AccessibleName = "Página siguiente";
            nextButton.Margin = Padding.Empty;
            nextButton.Click += (sender, args) => ChangePreviewPage(1);
            previewLabel = Caption("", 9, Muted);
            previewLabel.Dock = DockStyle.Fill;
            previewLabel.TextAlign = ContentAlignment.MiddleCenter;
            previewControls.Controls.Add(previousButton, 0, 0);
            previewControls.Controls.Add(previewLabel, 1, 0);
            previewControls.Controls.Add(nextButton, 2, 0);
            previewLayout.Controls.Add(previewControls, 0, 2);

            optionsPanel = Card(new Padding(0, 10, 0, 0));
            optionLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
            optionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 154));
            optionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            optionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            optionLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            optionsPanel.Controls.Add(optionLayout);
            optionLabel = Caption("", 10, Ink, FontStyle.Bold);
            optionLabel.Dock = DockStyle.Top;
            optionLabel.Height = 28;
            var optionHeading = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            workflowButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            var openWorkflow = ActionButton("Abrir…", 65);
            var saveWorkflow = ActionButton("Guardar…", 76);
            openWorkflow.Height = saveWorkflow.Height = 26;
            openWorkflow.Click += (_, _) => LoadWorkflow();
            saveWorkflow.Click += (_, _) => SaveWorkflow();
            workflowButtons.Controls.AddRange(new Control[] { openWorkflow, saveWorkflow });
            optionHeading.Controls.Add(workflowButtons);
            optionHeading.Controls.Add(optionLabel);
            optionLayout.Controls.Add(optionHeading, 0, 0);
            var optionEntry = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            optionText = new TextBox { Dock = DockStyle.Fill, MaxLength = 1024, Margin = Padding.Empty };
            optionText.TextChanged += (sender, args) => { UpdateActions(); preview.Invalidate(); };
            choiceList = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            optionEntry.Controls.Add(optionText);
            optionEntry.Controls.Add(choiceList);
            optionLayout.Controls.Add(optionEntry, 1, 0);
            optionHintLabel = Caption("", 9, Muted);
            optionHintLabel.Dock = DockStyle.Fill;
            optionHintLabel.TextAlign = ContentAlignment.MiddleLeft;
            optionLayout.Controls.Add(optionHintLabel, 1, 1);
            workspace.Controls.Add(optionsPanel, 0, 2);

            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
                Padding = new Padding(0, 10, 0, 0), Margin = Padding.Empty
            };
            footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            workspace.Controls.Add(footer, 0, 3);

            var submitActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty
            };
            runButton = ActionButton("Procesar", 150, primary: true);
            runButton.Height = 36;
            runButton.Click += async (sender, args) => await RunOperationAsync();
            AcceptButton = runButton;
            resultButton = ActionButton("Abrir resultado", 138);
            resultButton.Height = 36;
            resultButton.Click += (sender, args) => OpenResult();
            submitActions.Controls.AddRange(new Control[] { runButton, resultButton });
            footer.Controls.Add(submitActions, 0, 0);

            progress = new ProgressBar
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty,
                MarqueeAnimationSpeed = 30, AccessibleName = "Progreso"
            };
            footer.Controls.Add(progress, 0, 1);
            statusLabel = Caption("", 9.5f, Muted);
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.AccessibleName = "Estado";
            footer.Controls.Add(statusLabel, 0, 2);

            HookFileDrop(this);
            HookFileDrop(fileList);
            HookFileDrop(fileHintLabel);
            HookFileDrop(previewCanvas);
            HookFileDrop(previewMessage);
            HookFileDrop(preview);

            SelectOperation(Operations[0]);
            if (initialFiles != null && initialFiles.Length > 0)
            {
                Shown += (sender, args) =>
                {
                    Operation? matching = Operations.FirstOrDefault(entry => entry.SourceKind != SourceKind.Pdf &&
                        initialFiles.All(path => AcceptsPath(entry, path)));
                    if (matching != null)
                        SelectOperation(matching);
                    AddFiles(initialFiles);
                };
            }
            ResumeLayout(true);
        }

        private Control BuildRail()
        {
            var railPanel = new Panel { Dock = DockStyle.Fill, BackColor = Rail, Margin = Padding.Empty };
            var brand = new Panel { Dock = DockStyle.Top, Height = 81, Padding = new Padding(17, 17, 10, 11) };
            var emblem = Caption("PDF", 10, Color.White, FontStyle.Bold);
            emblem.Dock = DockStyle.Left;
            emblem.Width = 44;
            emblem.BackColor = Accent;
            emblem.TextAlign = ContentAlignment.MiddleCenter;
            var brandName = Caption("All-Star PDF", 15f, Color.White, FontStyle.Bold);
            brandName.Dock = DockStyle.Fill;
            brandName.Padding = new Padding(10, 0, 0, 0);
            brand.Controls.Add(brandName);
            brand.Controls.Add(emblem);

            var local = Caption("Procesamiento local", 9, RailText);
            local.Dock = DockStyle.Bottom;
            local.Height = 39;
            local.Padding = new Padding(18, 0, 0, 0);
            var navigation = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, Padding = new Padding(12, 0, 9, 0), Margin = Padding.Empty
            };
            var searchBar = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(16, 0, 18, 4) };
            var search = new TextBox { Dock = DockStyle.Top, AccessibleName = "Buscar herramienta", MaxLength = 80 };
            var searchLabel = Caption("Buscar herramienta", 8.5f, RailText);
            searchLabel.Height = 18;
            searchLabel.Dock = DockStyle.Top;
            searchBar.Controls.Add(search);
            searchBar.Controls.Add(searchLabel);

            string? group = null;
            var headings = new Dictionary<string, Label>();
            foreach (var entry in Operations)
            {
                if (entry.Group != group)
                {
                    group = entry.Group;
                    var heading = Caption(group, 9, Color.FromArgb(172, 204, 202), FontStyle.Bold);
                    heading.Size = new Size(178, 23);
                    heading.Padding = new Padding(7, 0, 0, 0);
                    heading.Margin = new Padding(0, 7, 0, 0);
                    headings.Add(group, heading);
                    navigation.Controls.Add(heading);
                }

                var button = new Button
                {
                    Text = entry.Name, Width = 183, Height = 30, FlatStyle = FlatStyle.Flat,
                    ForeColor = RailText, BackColor = Rail, TextAlign = ContentAlignment.MiddleLeft,
                    UseVisualStyleBackColor = false, Margin = new Padding(0, 0, 0, 1),
                    Padding = new Padding(7, 0, 0, 0)
                };
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(37, 70, 74);
                button.Click += (sender, args) => SelectOperation(entry);
                operationButtons.Add(entry, button);
                navigation.Controls.Add(button);
            }

            search.TextChanged += (_, _) =>
            {
                navigation.SuspendLayout();
                try
                {
                    string text = search.Text.Trim();
                    var visibleGroups = new HashSet<string>();
                    CompareInfo compare = CultureInfo.CurrentCulture.CompareInfo;
                    const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
                    foreach (var pair in operationButtons)
                    {
                        bool visible = text.Length == 0 || compare.IndexOf(pair.Key.Name, text, options) >= 0 ||
                            compare.IndexOf(pair.Key.Group, text, options) >= 0;
                        pair.Value.Visible = visible;
                        if (visible)
                            visibleGroups.Add(pair.Key.Group);
                    }

                    foreach (var heading in headings)
                        heading.Value.Visible = visibleGroups.Contains(heading.Key);
                    navigation.AutoScrollPosition = Point.Empty;
                }
                finally
                {
                    navigation.ResumeLayout();
                }
            };

            railPanel.Controls.Add(navigation);
            railPanel.Controls.Add(local);
            railPanel.Controls.Add(searchBar);
            railPanel.Controls.Add(brand);
            return railPanel;
        }

        private void SelectOperation(Operation selected)
        {
            if (processing || operation == selected)
                return;

            operation = selected;
            redactionStart = null;
            foreach (var entry in operationButtons)
            {
                entry.Value.BackColor = entry.Key == operation ? Accent : Rail;
                entry.Value.ForeColor = entry.Key == operation ? Color.White : RailText;
            }

            titleLabel.Text = operation.Name;
            descriptionLabel.Text = operation.Description;
            fileHintLabel.Text = operation.SourceKind switch
            {
                SourceKind.Image => "Arrastra imágenes JPG o PNG aquí.",
                SourceKind.Office => "Arrastra un archivo de Word, Excel, PowerPoint u OpenDocument.",
                SourceKind.Html => "Arrastra un archivo .html o .htm aquí.",
                _ when operation.Kind == ActionKind.Compare => "Añade el PDF anterior y después el nuevo.",
                _ when operation.Multiple => "Arrastra varios PDF aquí o añádelos.",
                _ => "Arrastra un PDF aquí o selecciónalo."
            };
            runButton.Text = operation.Name.Length > 18 ? "Procesar" : operation.Name;

            ConfigureOption();
            KeepCompatibleFiles();
            ClearResult();
            SetStatus(ReadyMessage());
            OnFileSelectionChanged();
        }

        private void ConfigureOption()
        {
            InputKind input = operation.Input;
            bool hasOption = input != InputKind.None;
            bool web = input == InputKind.WebAddress;
            bool usesChoice = input is InputKind.Angle or InputKind.Compression or InputKind.OcrLanguage;
            bool multiline = input is InputKind.Fields or InputKind.Redaction or InputKind.Workflow;
            fileBody.Visible = !web;
            workspace.RowStyles[1].SizeType = web ? SizeType.Absolute : SizeType.Percent;
            workspace.RowStyles[1].Height = web ? 0 : 100;
            optionsPanel.Visible = hasOption;
            workspace.RowStyles[2].Height = hasOption ? LogicalToDeviceUnits(multiline ? 123 : 87) : 0;
            optionLayout.RowStyles[0].Height = LogicalToDeviceUnits(multiline ? 61 : 30);
            workflowButtons.Visible = input == InputKind.Workflow;
            optionText.Visible = hasOption && !usesChoice;
            optionText.Multiline = multiline;
            optionText.AcceptsReturn = multiline;
            optionText.ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None;
            optionText.UseSystemPasswordChar = input is InputKind.Password or InputKind.CertificatePassword;
            optionText.MaxLength = operation.Input == InputKind.Watermark ? 120 : 4096;
            optionText.Clear();
            choiceList.Visible = usesChoice;
            choiceList.Items.Clear();
            switch (input)
            {
                case InputKind.Range:
                    optionLabel.Text = "Páginas";
                    optionHintLabel.Text = operation.Kind == ActionKind.Reorder ?
                        "Indica el orden. Ejemplo: 3,1,2,4-6." : "Separa páginas y rangos con comas. Ejemplo: 1,3-5.";
                    break;
                case InputKind.Password:
                    optionLabel.Text = "Contraseña";
                    optionHintLabel.Text = operation.Kind == ActionKind.Protect ?
                        "Deberás introducirla para abrir el PDF." : "Introduce la contraseña de propietario del archivo.";
                    break;
                case InputKind.CertificatePassword:
                    optionLabel.Text = "Contraseña del PFX/P12";
                    optionHintLabel.Text = "Puedes dejarla vacía si tu certificado no tiene contraseña.";
                    break;
                case InputKind.Watermark:
                    optionLabel.Text = "Texto";
                    optionHintLabel.Text = "Hasta 120 caracteres. Se aplicará en todas las páginas.";
                    break;
                case InputKind.Angle:
                    optionLabel.Text = "Ángulo";
                    optionHintLabel.Text = "El giro se aplica a todas las páginas.";
                    choiceList.Items.AddRange(new object[] { "90° a la derecha", "180°", "90° a la izquierda" });
                    break;
                case InputKind.Compression:
                    optionLabel.Text = "Nivel";
                    optionHintLabel.Text = "Equilibrada y Fuerte pueden reducir la calidad de las imágenes.";
                    choiceList.Items.AddRange(new object[] { "Sin pérdida", "Equilibrada", "Fuerte" });
                    break;
                case InputKind.OcrLanguage:
                    optionLabel.Text = "Idioma";
                    optionHintLabel.Text = "Elige los idiomas del texto escaneado.";
                    choiceList.Items.AddRange(new object[] { "Español", "Inglés", "Español e inglés" });
                    break;
                case InputKind.SplitRanges:
                    optionLabel.Text = "Grupos (opcional)";
                    optionHintLabel.Text = "Ejemplo: 1-3 / 4,6. En blanco, separa cada página.";
                    break;
                case InputKind.Margins:
                    optionLabel.Text = "Márgenes en mm";
                    optionHintLabel.Text = "Usa un valor único o indica arriba / derecha / abajo / izquierda.";
                    break;
                case InputKind.Fields:
                    optionLabel.Text = "Campos";
                    optionHintLabel.Text = "Escribe nombre=valor en una línea por campo. Para casillas usa sí o no.";
                    break;
                case InputKind.PositionedText:
                    optionLabel.Text = "Posición y texto";
                    optionHintLabel.Text = "Página | izquierda % | arriba % | texto. Ejemplo: 1 | 10 | 20 | Revisado.";
                    break;
                case InputKind.Redaction:
                    optionLabel.Text = "Zonas de censura";
                    optionHintLabel.Text = "Arrastra sobre la vista previa o escribe página / izquierda / arriba / ancho / alto en %.";
                    break;
                case InputKind.Workflow:
                    optionLabel.Text = "Pasos";
                    optionHintLabel.Text = "Un paso por línea. Ejemplos: numerar, comprimir, marca | Borrador, recortar | 5, ocr | spa.";
                    break;
                case InputKind.WebAddress:
                    optionLabel.Text = "Dirección web";
                    optionHintLabel.Text = "Pega una dirección HTTP o HTTPS. Las páginas en línea necesitan conexión.";
                    break;
            }
            optionText.AccessibleName = optionLabel.Text;
            choiceList.AccessibleName = optionLabel.Text;
            if (usesChoice)
                choiceList.SelectedIndex = 0;
        }

        private const string WorkflowFilter = "Flujo de All-Star PDF|*.flujo-pdf";

        private void LoadWorkflow()
        {
            using var dialog = new OpenFileDialog { Filter = WorkflowFilter, RestoreDirectory = true };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > optionText.MaxLength * 4L + 3)
                    throw new InvalidDataException("El archivo de flujo supera el tamaño permitido.");
                string configuration = File.ReadAllText(dialog.FileName);
                if (configuration.Length > optionText.MaxLength)
                    throw new InvalidDataException("El archivo de flujo supera el tamaño permitido.");
                PdfTools.ValidateWorkflow(configuration);
                optionText.Text = configuration;
                SetStatus("Flujo cargado.");
            }
            catch (Exception error) { SetStatus(GetErrorMessage(error), error: true); }
        }

        private void SaveWorkflow()
        {
            try
            {
                PdfTools.ValidateWorkflow(optionText.Text);
                using var dialog = new SaveFileDialog { Filter = WorkflowFilter, DefaultExt = "flujo-pdf", RestoreDirectory = true };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(dialog.FileName, optionText.Text);
                    SetStatus("Flujo guardado.");
                }
            }
            catch (Exception error) { SetStatus(GetErrorMessage(error), error: true); }
        }

        private void KeepCompatibleFiles()
        {
            updatingFiles = true;
            try
            {
                for (int index = fileList.Items.Count - 1; index >= 0; index--)
                {
                    if (!AcceptsPath(operation, (string)fileList.Items[index].Tag))
                        fileList.Items.RemoveAt(index);
                }
                if (!operation.Multiple && fileList.Items.Count > 1)
                {
                    ListViewItem keep = fileList.SelectedItems.Count > 0 ? fileList.SelectedItems[0] : fileList.Items[0];
                    for (int index = fileList.Items.Count - 1; index >= 0; index--)
                    {
                        if (fileList.Items[index] != keep)
                            fileList.Items.RemoveAt(index);
                    }
                }
                if (operation.Kind == ActionKind.Compare)
                {
                    while (fileList.Items.Count > 2)
                        fileList.Items.RemoveAt(fileList.Items.Count - 1);
                }
                if (fileList.Items.Count > 0 && fileList.SelectedItems.Count == 0)
                    fileList.Items[0].Selected = true;
            }
            finally
            {
                updatingFiles = false;
            }
        }

        private void ChooseFiles()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Seleccionar archivos",
                Filter = operation.SourceKind switch
                {
                    SourceKind.Image => "Imágenes JPG y PNG|*.jpg;*.jpeg;*.png",
                    SourceKind.Office => "Archivos Office y OpenDocument|*.doc;*.docx;*.odt;*.xls;*.xlsx;*.ods;*.ppt;*.pptx;*.odp",
                    SourceKind.Html => "Archivos HTML|*.html;*.htm",
                    _ => "Documentos PDF|*.pdf"
                },
                Multiselect = operation.Multiple,
                RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    AddFiles(dialog.FileNames);
            }
        }

        private void AddFiles(IEnumerable<string> paths)
        {
            if (processing)
                return;

            var accepted = new List<string>();
            int rejected = 0;
            foreach (string file in paths)
            {
                if (AcceptsPath(operation, file) && File.Exists(file))
                    accepted.Add(Path.GetFullPath(file));
                else
                    rejected++;
            }
            if (!operation.Multiple && accepted.Count > 1)
            {
                SetStatus("Esta operación admite un solo archivo.", error: true);
                return;
            }
            if (accepted.Count == 0)
            {
                SetStatus("Selecciona un archivo que coincida con el formato de la herramienta.", error: true);
                return;
            }
            if (operation.Kind == ActionKind.Compare && fileList.Items.Cast<ListViewItem>().Select(item => (string)item.Tag)
                .Concat(accepted).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 2)
            {
                SetStatus("Selecciona exactamente dos PDF para comparar.", error: true);
                return;
            }

            updatingFiles = true;
            fileList.BeginUpdate();
            try
            {
                if (!operation.Multiple)
                    fileList.Items.Clear();
                var alreadyAdded = new HashSet<string>(
                    fileList.Items.Cast<ListViewItem>().Select(item => (string)item.Tag), StringComparer.OrdinalIgnoreCase);
                foreach (string fullPath in accepted)
                {
                    if (!alreadyAdded.Add(fullPath))
                        continue;
                    var item = new ListViewItem(Path.GetFileName(fullPath)) { Tag = fullPath, ToolTipText = fullPath };
                    item.SubItems.Add(GetSizeLabel(fullPath));
                    fileList.Items.Add(item);
                }
                if (fileList.SelectedItems.Count == 0)
                    fileList.Items[0].Selected = true;
            }
            finally
            {
                fileList.EndUpdate();
                updatingFiles = false;
            }

            ClearResult();
            SetStatus(rejected > 0 ? "Se añadieron los archivos compatibles. Revisa el formato de los demás." : ReadyMessage());
            OnFileSelectionChanged();
        }

        private void RemoveSelectedFile()
        {
            if (processing || fileList.SelectedIndices.Count == 0)
                return;
            int index = fileList.SelectedIndices[0];
            fileList.Items.RemoveAt(index);
            if (fileList.Items.Count > 0)
                fileList.Items[Math.Min(index, fileList.Items.Count - 1)].Selected = true;
            ClearResult();
            SetStatus(ReadyMessage());
            OnFileSelectionChanged();
        }

        private void MoveSelectedFile(int delta)
        {
            if (processing || fileList.SelectedIndices.Count == 0)
                return;
            int index = fileList.SelectedIndices[0];
            int target = index + delta;
            if (target < 0 || target >= fileList.Items.Count)
                return;
            var item = fileList.Items[index];
            updatingFiles = true;
            try
            {
                fileList.Items.RemoveAt(index);
                fileList.Items.Insert(target, item);
                item.Selected = true;
                item.EnsureVisible();
            }
            finally
            {
                updatingFiles = false;
            }
            ClearResult();
            SetStatus(ReadyMessage());
            OnFileSelectionChanged();
        }

        private void FileListKeyDown(object sender, KeyEventArgs args)
        {
            if (args.KeyCode == Keys.Delete)
            {
                RemoveSelectedFile();
                args.Handled = true;
            }
        }

        private void ResizeFileColumns()
        {
            if (fileList.Columns.Count > 1)
            {
                fileList.Columns[0].Width = Math.Max(80, fileList.ClientSize.Width -
                    fileList.Columns[1].Width - SystemInformation.VerticalScrollBarWidth);
            }
        }

        private void HookFileDrop(Control surface)
        {
            surface.AllowDrop = true;
            surface.DragEnter += (sender, args) =>
            {
                args.Effect = !processing && args.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            surface.DragDrop += (sender, args) =>
            {
                if (!processing && args.Data.GetData(DataFormats.FileDrop) is string[] paths)
                    AddFiles(paths);
            };
        }

        private void OnFileSelectionChanged()
        {
            if (updatingFiles)
                return;
            UpdateActions();
            string? selected = fileList.SelectedItems.Count == 0 ?
                (fileList.Items.Count == 0 ? null : (string)fileList.Items[0].Tag) :
                (string)fileList.SelectedItems[0].Tag;
            if (string.Equals(previewSource, selected, StringComparison.OrdinalIgnoreCase))
                return;

            if (operation.Kind == ActionKind.Redact)
                optionText.Clear();
            previewSource = selected;
            pageIndex = 0;
            pageCount = 0;
            _ = RefreshPreviewAsync();
        }

        private void ChangePreviewPage(int offset)
        {
            if (processing || pageIndex + offset < 0 || pageIndex + offset >= pageCount)
                return;
            pageIndex += offset;
            _ = RefreshPreviewAsync();
        }

        private async Task RefreshPreviewAsync()
        {
            int version = ++previewVersion;
            string? source = previewSource;
            int page = pageIndex;
            int count = pageCount;
            bool fromImage = operation.SourceKind == SourceKind.Image;
            SetPreview(null, source == null ? "Selecciona un archivo." : "Abriendo vista previa…");
            UpdateActions();
            if (source == null)
                return;
            if (operation.SourceKind is SourceKind.Office or SourceKind.Html)
            {
                SetPreview(null, "La vista previa estará disponible después de convertir a PDF.");
                return;
            }

            Bitmap? bitmap = null;
            try
            {
                await engineGate.WaitAsync();
                try
                {
                    if (IsDisposed || version != previewVersion)
                        return;
                    var result = await Task.Run(() =>
                    {
                        if (fromImage)
                            return (Bitmap: PdfTools.PreviewImage(source, 900), Count: 1);
                        int total = count > 0 ? count : PdfTools.GetPreviewPageCount(source);
                        return (Bitmap: PdfTools.Preview(source, page, 900), Count: total);
                    });
                    bitmap = result.Bitmap;
                    count = result.Count;
                }
                finally
                {
                    engineGate.Release();
                }

                if (IsDisposed || version != previewVersion)
                    return;
                pageCount = count;
                SetPreview(bitmap, "");
                bitmap = null;
            }
            catch (Exception)
            {
                if (!IsDisposed && version == previewVersion)
                    SetPreview(null, "No se pudo mostrar la vista previa.");
            }
            finally
            {
                bitmap?.Dispose();
                if (!IsDisposed && version == previewVersion)
                    UpdateActions();
            }
        }

        private Rectangle PreviewImageBounds()
        {
            if (preview.Image == null || preview.ClientSize.IsEmpty)
                return Rectangle.Empty;
            double scale = Math.Min(preview.ClientSize.Width / (double)preview.Image.Width,
                preview.ClientSize.Height / (double)preview.Image.Height);
            int width = (int)(preview.Image.Width * scale), height = (int)(preview.Image.Height * scale);
            return new Rectangle((preview.ClientSize.Width - width) / 2, (preview.ClientSize.Height - height) / 2, width, height);
        }

        private void StartRedaction(object? sender, MouseEventArgs args)
        {
            if (!processing && operation.Kind == ActionKind.Redact && args.Button == MouseButtons.Left &&
                PreviewImageBounds().Contains(args.Location))
            {
                redactionStart = redactionEnd = args.Location;
                preview.Capture = true;
            }
        }

        private void MoveRedaction(object? sender, MouseEventArgs args)
        {
            if (redactionStart == null)
                return;
            redactionEnd = args.Location;
            preview.Invalidate();
        }

        private void FinishRedaction(object? sender, MouseEventArgs args)
        {
            if (redactionStart is not Point start)
                return;

            redactionStart = null;
            preview.Capture = false;
            Rectangle bounds = PreviewImageBounds();
            Rectangle region = SelectionRectangle(start, args.Location, bounds);
            if (region.Width >= 3 && region.Height >= 3)
            {
                string line = string.Format(CultureInfo.InvariantCulture, "{0} / {1:0.######} / {2:0.######} / {3:0.######} / {4:0.######}",
                    pageIndex + 1, (region.Left - bounds.Left) * 100.0 / bounds.Width,
                    (region.Top - bounds.Top) * 100.0 / bounds.Height, region.Width * 100.0 / bounds.Width, region.Height * 100.0 / bounds.Height);
                string prefix = optionText.Text.TrimEnd();
                optionText.Text = prefix.Length == 0 ? line : prefix + Environment.NewLine + line;
                SetStatus("Zona añadida. Revisa los rectángulos antes de guardar el PDF.");
            }
            preview.Invalidate();
        }

        private void DrawRedactions(object? sender, PaintEventArgs args)
        {
            if (operation.Kind != ActionKind.Redact || pageCount <= 0 || preview.Image == null)
                return;

            Rectangle bounds = PreviewImageBounds();
            if (!string.IsNullOrWhiteSpace(optionText.Text))
            {
                try
                {
                    var regions = PdfTools.ParseRedactionRegions(optionText.Text, pageCount);
                    if (regions.TryGetValue(pageIndex, out var current))
                    {
                        using var completed = new SolidBrush(Color.FromArgb(193, Color.Black));
                        foreach (RectangleF region in current)
                            args.Graphics.FillRectangle(completed, bounds.X + region.X * bounds.Width,
                                bounds.Y + region.Y * bounds.Height, region.Width * bounds.Width, region.Height * bounds.Height);
                    }
                }
                catch (ArgumentException) { /* A partially typed line is validated when the user runs the operation. */ }
            }

            if (redactionStart is Point start)
            {
                using var selection = new SolidBrush(Color.FromArgb(126, Accent));
                args.Graphics.FillRectangle(selection, SelectionRectangle(start, redactionEnd, bounds));
            }
        }

        private static Rectangle SelectionRectangle(Point first, Point second, Rectangle bounds) =>
            Rectangle.Intersect(bounds, Rectangle.FromLTRB(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y),
                Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)));

        private async Task RunOperationAsync()
        {
            if (!CanRun())
                return;

            var selectedOperation = operation;
            string[] paths = fileList.Items.Cast<ListViewItem>().Select(item => (string)item.Tag).ToArray();
            string? destination;
            string? attachment = null;
            try
            {
                if (selectedOperation.Kind is ActionKind.Sign or ActionKind.StampSignature)
                {
                    attachment = ChooseAttachment(selectedOperation.Kind);
                    if (attachment == null)
                        return;
                }
                destination = ChooseDestination(selectedOperation, paths.FirstOrDefault());
            }
            catch (Exception error)
            {
                SetStatus(GetErrorMessage(error), error: true);
                return;
            }
            if (destination == null)
                return;

            string option = optionText.Text;
            int choice = choiceList.SelectedIndex;
            ClearResult();
            processing = true;
            SetStatus("Procesando archivos…");
            progress.Style = ProgressBarStyle.Marquee;
            UpdateActions();
            IProgress<(int Current, int Total)> report = new Progress<(int Current, int Total)>(step =>
            {
                if (processing && step.Total > 0)
                {
                    progress.Style = ProgressBarStyle.Blocks;
                    progress.Value = Math.Min(100, (int)(100L * step.Current / step.Total));
                    SetStatus($"OCR: {step.Current} de {step.Total} páginas.");
                }
            });

            try
            {
                await engineGate.WaitAsync();
                bool reduced;
                try
                {
                    reduced = await Task.Run(() => Execute(selectedOperation.Kind, paths, destination, option, choice,
                        attachment, (current, total) => report.Report((current, total))));
                }
                finally
                {
                    engineGate.Release();
                }
                resultPath = destination;
                if (selectedOperation.Kind == ActionKind.Compress && !reduced)
                    SetStatus("La compresión no redujo el tamaño. Se guardó una copia idéntica.");
                else
                    SetStatus(selectedOperation.IsFolder ? "Archivos guardados en la carpeta elegida." :
                        "Archivo guardado: " + Path.GetFileName(destination));
            }
            catch (Exception error)
            {
                SetStatus(GetErrorMessage(error), error: true);
            }
            finally
            {
                progress.Style = ProgressBarStyle.Blocks;
                progress.Value = resultPath == null ? 0 : 100;
                processing = false;
                if (selectedOperation.Input is InputKind.Password or InputKind.CertificatePassword)
                    optionText.Clear();
                UpdateActions();
            }
        }

        private string? ChooseAttachment(ActionKind kind)
        {
            bool certificate = kind == ActionKind.Sign;
            using var dialog = new OpenFileDialog
            {
                Title = certificate ? "Seleccionar certificado" : "Seleccionar imagen de la firma",
                Filter = certificate ? "Certificado PFX/P12|*.pfx;*.p12" : "Imágenes JPG y PNG|*.jpg;*.jpeg;*.png",
                RestoreDirectory = true
            };
            return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
        }

        private string? ChooseDestination(Operation selected, string? firstSource)
        {
            string sourceDirectory = Path.GetDirectoryName(firstSource) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (selected.IsFolder)
            {
                using (var dialog = new FolderBrowserDialog
                {
                    Description = "Selecciona dónde guardar los archivos.",
                    SelectedPath = sourceDirectory,
                    ShowNewFolderButton = true
                })
                {
                    return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
                }
            }

            using (var dialog = new SaveFileDialog
            {
                Title = "Guardar resultado",
                Filter = "Archivo " + selected.OutputExtension.TrimStart('.').ToUpperInvariant() + "|*" + selected.OutputExtension,
                AddExtension = true,
                DefaultExt = selected.OutputExtension.TrimStart('.'),
                OverwritePrompt = true,
                InitialDirectory = sourceDirectory,
                RestoreDirectory = true,
                FileName = firstSource == null ? "pagina-web.pdf" :
                    Path.GetFileNameWithoutExtension(firstSource) + "_" + selected.Suffix + selected.OutputExtension
            })
            {
                return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }
        }

        private static bool Execute(ActionKind kind, string[] paths, string output, string option, int choice,
            string? attachment, Action<int, int> progress)
        {
            switch (kind)
            {
                case ActionKind.Merge: PdfTools.Merge(paths, output); break;
                case ActionKind.Split: PdfTools.SplitRanges(paths[0], option, output); break;
                case ActionKind.Extract: PdfTools.SelectPages(paths[0], option, output); break;
                case ActionKind.Reorder: PdfTools.ReorderPages(paths[0], option, output); break;
                case ActionKind.Remove: PdfTools.ExcludePages(paths[0], option, output); break;
                case ActionKind.Rotate: PdfTools.Rotate(paths, new[] { 90, 180, 270 }[choice], output); break;
                case ActionKind.Crop: PdfTools.CropMargins(paths[0], option, output); break;
                case ActionKind.Compare: PdfTools.ComparePdfs(paths[0], paths[1], output); break;
                case ActionKind.Compress: return PdfTools.CompressWithProfile(paths[0], output, choice);
                case ActionKind.Repair: PdfTools.Repair(paths[0], output); break;
                case ActionKind.Ocr: PdfTools.RecognizeText(paths[0], output, new[] { "spa", "eng", "spa+eng" }[choice], progress); break;
                case ActionKind.FromImages: PdfTools.ImagesToPdf(paths, output); break;
                case ActionKind.FromOffice: PdfTools.OfficeToPdf(paths[0], output); break;
                case ActionKind.FromHtml: PdfTools.HtmlToPdf(paths[0], output); break;
                case ActionKind.FromWeb: PdfTools.WebPageToPdf(option, output); break;
                case ActionKind.ToJpeg: PdfTools.PdfToJpeg(paths[0], output); break;
                case ActionKind.ExtractImages: PdfTools.ExtractEmbeddedImages(paths[0], output); break;
                case ActionKind.ToWord: PdfTools.PdfToWord(paths[0], output); break;
                case ActionKind.ToExcel: PdfTools.PdfToExcel(paths[0], output); break;
                case ActionKind.ToPowerPoint: PdfTools.PdfToPowerPoint(paths[0], output); break;
                case ActionKind.ToMarkdown: PdfTools.ExportMarkdown(paths[0], output); break;
                case ActionKind.Summary: PdfTools.Summarize(paths[0], output); break;
                case ActionKind.ToArchive: PdfTools.ConvertToPdfA(paths[0], output); break;
                case ActionKind.AddText: PdfTools.AddText(paths[0], option, output); break;
                case ActionKind.FillForm: PdfTools.FillForm(paths[0], option, output); break;
                case ActionKind.Protect: PdfTools.Protect(paths[0], option, output); break;
                case ActionKind.Unlock: PdfTools.Unlock(paths[0], option, output); break;
                case ActionKind.Redact: PdfTools.Redact(paths[0], option, output); break;
                case ActionKind.StampSignature: PdfTools.StampSignature(paths[0], attachment!, output); break;
                case ActionKind.Sign: PdfTools.SignWithCertificate(paths[0], attachment!, option, output); break;
                case ActionKind.Workflow: PdfTools.RunWorkflow(paths[0], option, output); break;
                case ActionKind.Watermark: PdfTools.AddWatermark(paths[0], option, output); break;
                case ActionKind.Number: PdfTools.AddPageNumbers(paths[0], output); break;
                default: throw new InvalidOperationException("La herramienta seleccionada no está disponible.");
            }
            return true;
        }

        private void OpenResult()
        {
            if (resultPath == null)
                return;
            try
            {
                using (Process.Start(new ProcessStartInfo(resultPath) { UseShellExecute = true })) { }
            }
            catch (Exception)
            {
                SetStatus("Windows no pudo abrir el resultado. Ubicación: " + resultPath, error: true);
            }
        }

        private void UpdateActions()
        {
            if (operation == null)
                return;
            int count = fileList.Items.Count;
            int selected = fileList.SelectedIndices.Count == 0 ? -1 : fileList.SelectedIndices[0];
            fileCountLabel.Text = count == 1 ? "1 archivo" : count + " archivos";
            foreach (var button in operationButtons.Values)
                button.Enabled = !processing;
            fileList.Enabled = !processing;
            addButton.Enabled = !processing;
            removeButton.Enabled = !processing && selected >= 0;
            moveUpButton.Enabled = !processing && operation.Multiple && selected > 0;
            moveDownButton.Enabled = !processing && operation.Multiple && selected >= 0 && selected < count - 1;
            optionText.Enabled = !processing;
            choiceList.Enabled = !processing;
            workflowButtons.Enabled = !processing;
            runButton.Enabled = CanRun();
            resultButton.Enabled = !processing && resultPath != null &&
                (File.Exists(resultPath) || Directory.Exists(resultPath));
            previousButton.Enabled = !processing && pageIndex > 0;
            nextButton.Enabled = !processing && pageIndex + 1 < pageCount;
            previewLabel.Text = pageCount > 0 && operation.SourceKind == SourceKind.Pdf ?
                "Página " + (pageIndex + 1) + " de " + pageCount : "";
        }

        private bool CanRun()
        {
            if (operation.SourceKind == SourceKind.Web)
                return !processing && !string.IsNullOrWhiteSpace(optionText.Text);
            int minimum = operation.Kind is ActionKind.Merge or ActionKind.Compare ? 2 : 1;
            if (processing || fileList.Items.Count < minimum)
                return false;
            return operation.Input switch
            {
                InputKind.None or InputKind.SplitRanges or InputKind.CertificatePassword => true,
                InputKind.Angle or InputKind.Compression or InputKind.OcrLanguage => choiceList.SelectedIndex >= 0,
                InputKind.Password => optionText.Text.Length > 0,
                _ => !string.IsNullOrWhiteSpace(optionText.Text)
            };
        }

        private string ReadyMessage()
        {
            if (operation.SourceKind == SourceKind.Web)
                return "Introduce la dirección de la página que quieres convertir.";
            int count = fileList.Items.Count;
            if (count == 0)
                return "Selecciona los archivos que quieras procesar.";
            if (count == 1 && operation.Kind == ActionKind.Merge)
                return "Añade al menos dos documentos para unirlos.";
            if (count == 1 && operation.Kind == ActionKind.Compare)
                return "Añade un segundo documento para compararlos.";
            return operation.Input == InputKind.None ?
                "Pulsa «" + runButton.Text + "» para elegir dónde guardar." :
                "Configura la herramienta y elige dónde guardar el resultado.";
        }

        private void ClearResult()
        {
            resultPath = null;
            progress.Value = 0;
        }

        private void SetStatus(string message, bool error = false)
        {
            statusLabel.ForeColor = error ? Color.FromArgb(151, 44, 37) : Muted;
            statusLabel.Text = message;
        }

        private void SetPreview(Image? image, string message)
        {
            var previous = preview.Image;
            preview.Image = image;
            previous?.Dispose();
            previewMessage.Text = message;
            previewMessage.Visible = image == null;
            if (image == null)
                previewMessage.BringToFront();
        }

        protected override void OnShown(EventArgs args)
        {
            Rectangle display = Screen.GetWorkingArea(this);
            if (Width > display.Width || Height > display.Height)
            {
                int width = Math.Min(Width, display.Width);
                int height = Math.Min(Height, display.Height);
                SetBounds(display.Left + (display.Width - width) / 2,
                    display.Top + (display.Height - height) / 2, width, height);
            }
            base.OnShown(args);
        }

        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (processing && args.CloseReason == CloseReason.UserClosing)
            {
                args.Cancel = true;
                SetStatus("Espera a que termine el procesamiento antes de cerrar.");
            }
            base.OnFormClosing(args);
        }

        protected override void OnFormClosed(FormClosedEventArgs args)
        {
            previewVersion++;
            redactionStart = null;
            SetPreview(null, "");
            base.OnFormClosed(args);
        }

        private static string GetSizeLabel(string path)
        {
            try
            {
                long bytes = new FileInfo(path).Length;
                if (bytes >= 1024L * 1024 * 1024)
                    return (bytes / (1024d * 1024 * 1024)).ToString("0.#", CultureInfo.CurrentCulture) + " GB";
                if (bytes >= 1024L * 1024)
                    return (bytes / (1024d * 1024)).ToString("0.#", CultureInfo.CurrentCulture) + " MB";
                if (bytes >= 1024)
                    return (bytes / 1024d).ToString("0.#", CultureInfo.CurrentCulture) + " KB";
                return bytes + " B";
            }
            catch (IOException) { return "—"; }
            catch (UnauthorizedAccessException) { return "—"; }
        }

        private static bool AcceptsPath(Operation selected, string? path)
        {
            if (path == null || string.IsNullOrWhiteSpace(path))
                return false;
            if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return false;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            return selected.SourceKind switch
            {
                SourceKind.Image => extension is ".jpg" or ".jpeg" or ".png",
                SourceKind.Office => extension is ".doc" or ".docx" or ".odt" or ".xls" or ".xlsx" or ".ods" or ".ppt" or ".pptx" or ".odp",
                SourceKind.Html => extension is ".html" or ".htm",
                SourceKind.Web => false,
                _ => extension == ".pdf"
            };
        }

        private static string GetErrorMessage(Exception error)
        {
            if (error is UnauthorizedAccessException)
                return "No tienes permiso para acceder a uno de los archivos o guardar en esa carpeta.";
            if (error is FileNotFoundException)
                return "Uno de los archivos seleccionados ya no está disponible.";
            if (error is ArgumentException || error is IOException || error is InvalidDataException ||
                error is InvalidOperationException || error is NotSupportedException)
                return error.Message;
            return "Ocurrió un error al procesar el archivo. Comprueba que se pueda abrir e inténtalo otra vez.";
        }

        private static Panel Card(Padding margin)
        {
            return new Panel
            {
                Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 9, 12, 9),
                Margin = margin, BorderStyle = BorderStyle.FixedSingle
            };
        }

        private static Label Caption(string text, float size, Color color, FontStyle style = FontStyle.Regular)
        {
            return new Label
            {
                Text = text, Font = new Font("Segoe UI", size, style), ForeColor = color,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, AutoEllipsis = true, UseMnemonic = false
            };
        }

        private static Button ActionButton(string text, int width, bool primary = false)
        {
            var button = new Button
            {
                Text = text, Width = width, Height = 32, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
                BackColor = primary ? Accent : Color.White, ForeColor = primary ? Color.White : Ink,
                Margin = new Padding(0, 0, 5, 0)
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Border;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(0, 83, 73) : Canvas;
            return button;
        }

        private enum ActionKind
        {
            Merge, Split, Extract, Remove, Reorder, Rotate, Crop, Compare, Compress, Repair, Ocr,
            FromImages, FromOffice, FromHtml, FromWeb, ToJpeg, ExtractImages, ToWord, ToExcel, ToPowerPoint, ToMarkdown, Summary, ToArchive,
            AddText, FillForm, Protect, Unlock, Redact, StampSignature, Sign, Watermark, Number, Workflow
        }
        private enum InputKind
        {
            None, Range, Password, CertificatePassword, Watermark, Angle, Compression, OcrLanguage,
            SplitRanges, Margins, Fields, PositionedText, Redaction, Workflow, WebAddress
        }
        private enum SourceKind { Pdf, Image, Office, Html, Web }

        private sealed class Operation
        {
            public Operation(ActionKind kind, string group, string name, string description, string? suffix,
                InputKind input = InputKind.None, bool multiple = false, SourceKind sourceKind = SourceKind.Pdf,
                string outputExtension = ".pdf")
            {
                Kind = kind;
                Group = group;
                Name = name;
                Description = description;
                Suffix = suffix;
                Input = input;
                Multiple = multiple;
                SourceKind = sourceKind;
                OutputExtension = outputExtension;
            }

            public ActionKind Kind { get; }
            public string Group { get; }
            public string Name { get; }
            public string Description { get; }
            public string? Suffix { get; }
            public InputKind Input { get; }
            public bool Multiple { get; }
            public SourceKind SourceKind { get; }
            public string OutputExtension { get; }
            public bool IsFolder => Suffix == null;
        }
    }
}
