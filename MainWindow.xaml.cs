using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualBasic;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Xml.Linq;

namespace CoiDataExtractor
{
    // ==========================================
    // Modèles de données
    // ==========================================
    public class AnalysisLogEntry
    {
        public string FileName { get; set; } = string.Empty;
        public int MachinesCount { get; set; }
        public int RecipesCount { get; set; }
        public string Status { get; set; } = "OK";
    }


    public class ExtractedData
    {
        [JsonPropertyOrder(-6)]
        [JsonPropertyName("_generator")]
        public string Generator { get; set; } = $"CoiDataExtractor v{LocalizationManager.AppVersion}";
        //public string Generator { get; set; } = $"CoiDataExtractor v{MainWindow.AppVersion}";

        [JsonPropertyOrder(-5)]
        [JsonPropertyName("_repository")]
        public string Repository { get; set; } = "https://github.com/Raph42/CoiDataExtractor";

        [JsonPropertyOrder(-4)]
        [JsonPropertyName("_license")]
        public string License { get; set; } = "MIT License (https://opensource.org/licenses/MIT)";

        [JsonPropertyOrder(-3)]
        [JsonPropertyName("_notice")]
        public string Notice { get; set; } = "Generated automatically from Captain of Industry game files.";

        [JsonPropertyOrder(-2)]
        [JsonPropertyName("gameVersion")]
        public string GameVersion { get; set; } = string.Empty;

        public List<ProductInfo> Products { get; set; } = new();
        public List<MachineModel> Machines { get; set; } = new();
        public List<RecipeModel> Recipes { get; set; } = new();

        [JsonIgnore]
        public List<AnalysisLogEntry> Logs { get; set; } = new();

    }


    public class ProductInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string TransportType { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;

        [JsonIgnore]
        public bool IsFallbackColor { get; set; } = false;

        public string IconPath { get; set; } = string.Empty;

        public string Image { get; set; } = string.Empty;

        [JsonIgnore]
        public bool IsFallbackIcon { get; set; } = false;
    }


    public class ResourceFallbackItem
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("color")]
        public string Color { get; set; } = string.Empty;

        [JsonPropertyName("image")]
        public string Image { get; set; } = string.Empty;
    }


    public class CostItem
    {
        public double Quantity { get; set; }
        public string ProductId { get; set; } = string.Empty;
    }


    public class ParsedMachineCost
    {
        public int Workers { get; set; } = 0;
        public List<CostItem> Maintenance { get; set; } = new();
        public List<CostItem> Materials { get; set; } = new();
    }


    public class MachineModel
    {
        [JsonIgnore]
        public string SourceFile { get; set; } = string.Empty;

        [JsonIgnore]
        public string VariableName { get; set; } = string.Empty;
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        // Renommé dans le JSON et stocké sous forme de nombre entier en kW
        [JsonPropertyName("ElectricityConsumptionKW")]
        public int ElectricityConsumptionKW { get; set; } = 0;

        // Nombre d'ouvriers
        public int Workers { get; set; } = 0;

        // Maintenance sous forme d'objet JSON { Quantity, ProductId }
        public List<CostItem> Maintenance { get; set; } = new();

        // Affichage lisible pour le DataGrid WPF (exclue du JSON)
        [JsonIgnore]
        public string MaintenanceDisplay => Maintenance.Count > 0
            ? string.Join(", ", Maintenance.Select(m => $"{m.Quantity}x {m.ProductId}"))
            : "-";


        // Matériaux de construction (ex: [{ Quantity: 30, ProductId: "ConstructionParts2" }])
        public List<CostItem> ConstructionCost { get; set; } = new();

        // Propriété d'affichage lisible pour le DataGrid WPF (exclue du JSON)
        [JsonIgnore]
        public string ConstructionCostDisplay => ConstructionCost.Count > 0
            ? string.Join(", ", ConstructionCost.Select(c => $"{c.Quantity}x {c.ProductId}"))
            : "Free";


        public string IconOrPrefab { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string? NextTierId { get; set; }
    }


    public class RecipeItem
    {
        public double Quantity { get; set; }
        public string ProductId { get; set; } = string.Empty;

        // Ignorés lors de l'enregistrement JSON mais utilisés pour l'affichage WPF
        [JsonIgnore]
        public string ProductName { get; set; } = string.Empty;

        [JsonIgnore]
        public string TransportType { get; set; } = string.Empty;

        [JsonIgnore]
        public string Color { get; set; } = string.Empty;

        [JsonIgnore]
        public string IconPath { get; set; } = string.Empty;
    }


    public class MachineBinding
    {
        public string MachineId { get; set; } = string.Empty;
        public string DurationSeconde { get; set; } = string.Empty;
        public int OutputMultiplier { get; set; } = 1;
    }


    public class RecipeLevel
    {
        // Numéro du palier (0 = bâtiment à l'arrêt, 1..MaxLevel = paliers actifs)
        public int Level { get; set; }

        // Ingrédients / consommations exacts pour ce palier
        public List<RecipeItem> Inputs { get; set; } = new();

        // Produits / sorties exacts pour ce palier
        public List<RecipeItem> Outputs { get; set; } = new();
    }


    public class RecipeModel
    {
        public string RecipeId { get; set; } = string.Empty;

        // Nom du fichier source pour l'affichage (exclu du JSON)
        [JsonIgnore]
        public string SourceFile { get; set; } = string.Empty;

        // Niveau maximal réglable (ex: 48 pour DataCenter, 3 ou 4 pour les réacteurs).
        // Ignoré lors de l'export JSON si null (pour toutes les recettes standards).
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? MaxLevel { get; set; }

        // Entrées de base de la recette (correspond au niveau 0 / arrêt pour les machines à paliers)
        public List<RecipeItem> Inputs { get; set; } = new();

        // Sorties de base de la recette (correspond au niveau 0 / arrêt pour les machines à paliers)
        public List<RecipeItem> Outputs { get; set; } = new();

        // Liste complète des paliers pré-calculés en dur (de 0 à MaxLevel).
        // Ignorée lors de l'export JSON si null (pour toutes les recettes standards).
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<RecipeLevel>? Levels { get; set; }

        public List<MachineBinding> MachineBindings { get; set; } = new();

        [JsonIgnore]
        public string InputsDisplay => Levels != null && Levels.Count > 1
                    ? $"[0..{MaxLevel}] Lvl1: " + string.Join(", ", Levels[1].Inputs.Select(i =>
                        $"{i.Quantity}x {(!string.IsNullOrEmpty(i.ProductName) ? i.ProductName : i.ProductId)} ({i.TransportType})"))
                    : string.Join(", ", Inputs.Select(i =>
                        $"{i.Quantity}x {(!string.IsNullOrEmpty(i.ProductName) ? i.ProductName : i.ProductId)} ({i.TransportType})"));

        [JsonIgnore]
        public string OutputsDisplay => Levels != null && Levels.Count > 1
            ? $"[0..{MaxLevel}] Lvl1: " + string.Join(", ", Levels[1].Outputs.Select(o =>
                $"{o.Quantity}x {(!string.IsNullOrEmpty(o.ProductName) ? o.ProductName : o.ProductId)} ({o.TransportType})"))
            : string.Join(", ", Outputs.Select(o =>
                $"{o.Quantity}x {(!string.IsNullOrEmpty(o.ProductName) ? o.ProductName : o.ProductId)} ({o.TransportType})"));

        // Affichage propre sans double parenthèse ni ".Seconds(s)"
        [JsonIgnore]
        public string BindingsDisplay => string.Join(" | ", MachineBindings.Select(b =>
        {
            // Nettoie tout résidu de ".Seconds", de parenthèses '(' ou ')' et de 's'
            string dur = (b.DurationSeconde ?? "")
                .Replace(".Seconds()", "")
                .Replace("Seconds()", "")
                .Replace("(", "")
                .Replace(")", "")
                .TrimEnd('s')
                .Trim();

            string mult = b.OutputMultiplier > 1 ? $", x{b.OutputMultiplier}" : "";
            return $"{b.MachineId} ({dur}s{mult})";
        }));

    }


    public partial class MainWindow : Window
    {
        private ExtractedData _data = new();
        //public const string AppVersion = "1.02";

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var loc = LocalizationManager.Instance;

            var dialog = new OpenFolderDialog
            {
                Title = "Sélectionner le dossier contenant les fichiers .cs"
            };

            if (dialog.ShowDialog() == true)
            {
                string folder = dialog.FolderName;

                // 1. Vérification de la présence obligatoire de Ids.cs
                bool hasIdsFile = Directory.EnumerateFiles(folder, "Ids.cs", SearchOption.AllDirectories).Any();

                if (!hasIdsFile)
                {
                    MessageBox.Show(
                        loc.DialogMissingIdsText,
                        loc.DialogMissingIdsTitle,
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    LblStatus.Text = loc.StatusMissingIds;
                    return;
                }

                // 2. Vérification de Costs.cs
                bool hasCostsFile = Directory.EnumerateFiles(folder, "Costs.cs", SearchOption.AllDirectories).Any();
                if (!hasCostsFile)
                {
                    MessageBox.Show(
                        loc.DialogMissingCostsText,
                        loc.DialogMissingIdsTitle,
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    LblStatus.Text = loc.StatusMissingCosts;
                    return;
                }

                TxtFolderPath.Text = folder;
                LblStatus.Text = loc.StatusParsing;
                BtnSaveJson.IsEnabled = false;

                _data = await Task.Run(() => ProcessFolder(folder));

                DgProducts.ItemsSource = _data.Products;
                DgMachines.ItemsSource = _data.Machines;
                DgRecipes.ItemsSource = _data.Recipes;
                DgLogs.ItemsSource = _data.Logs;

                // Affichage du récapitulatif total dans l'onglet Logs
                LblLogSummary.Text = LocalizationManager.Instance.GetLogSummary(_data.Products.Count, _data.Machines.Count, _data.Recipes.Count);
                PnlLogSummary.Visibility = Visibility.Visible;

                LblStatus.Text = loc.GetStatusDone(_data.Products.Count, _data.Machines.Count, _data.Recipes.Count);
                //LblStatus.Text = $"{_data.Products.Count} products, {_data.Machines.Count} machines, {_data.Recipes.Count} recipes loaded.";

                BtnSaveJson.IsEnabled = _data.Products.Count > 0 || _data.Machines.Count > 0 || _data.Recipes.Count > 0;
            }
        }


        private void BtnSaveJson_Click(object sender, RoutedEventArgs e)
        {
            var loc = LocalizationManager.Instance;

            var saveDialog = new SaveFileDialog
            {
                Filter = "Fichier JSON (*.json)|*.json",
                FileName = "captain_of_industry_data.json"
            };

            if (saveDialog.ShowDialog() == true)
            {
                // 1. Récupération des préfixes configurés (avec valeurs par défaut de secours)
                string resPrefix = string.IsNullOrWhiteSpace(TxtResourcePathPrefix.Text)
                    ? "/images/resources/"
                    : TxtResourcePathPrefix.Text.Trim();
                if (!resPrefix.EndsWith("/")) resPrefix += "/";

                string bldPrefix = string.IsNullOrWhiteSpace(TxtBuildingPathPrefix.Text)
                    ? "/images/buildings/"
                    : TxtBuildingPathPrefix.Text.Trim();
                if (!bldPrefix.EndsWith("/")) bldPrefix += "/";

                // 2. Application de la propriété Image pour chaque produit
                foreach (var prod in _data.Products)
                {
                    //prod.Image = $"{resPrefix}{prod.Id}.png";

                    // Extrait le nom du fichier sans extension depuis IconPath (ex: "Assets/.../Acid.svg" -> "Acid")
                    // Si IconPath est vide, on prend prod.Id par sécurité
                    string imageName = !string.IsNullOrWhiteSpace(prod.IconPath)
                        ? Path.GetFileNameWithoutExtension(prod.IconPath)
                        : prod.Id;

                    prod.Image = $"{resPrefix}{imageName}.png";
                }

                // 3. Application de la propriété Image pour chaque machine
                foreach (var machine in _data.Machines)
                {
                    machine.Image = $"{bldPrefix}{machine.Id}.png";
                }

                // 4. Métadonnées de version
                //string version = string.IsNullOrWhiteSpace(TxtGameVersion.Text) ? "0.8.8" : TxtGameVersion.Text.Trim();
                string version = string.IsNullOrWhiteSpace(TxtGameVersion.Text)
                                ? LocalizationManager.GameVersion
                                : TxtGameVersion.Text.Trim();

                // Attribution de la version aux métadonnées du JSON à exporter
                _data.GameVersion = version;

                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                string json = JsonSerializer.Serialize(_data, options);
                File.WriteAllText(saveDialog.FileName, json);

                MessageBox.Show($"{loc.DialogExportSuccessText}{saveDialog.FileName}",
                    loc.DialogExportSuccessTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }


        private ExtractedData ProcessFolder(string folderPath)
        {
            var aggregatedData = new ExtractedData();
            var productsCatalog = new Dictionary<string, ProductInfo>(StringComparer.OrdinalIgnoreCase);
            var costsCatalog = new Dictionary<string, ParsedMachineCost>(StringComparer.OrdinalIgnoreCase);

            var fallbackColors = LoadFallbackColors(folderPath);
            var files = Directory.GetFiles(folderPath, "*.cs", SearchOption.AllDirectories).ToList();

            // 1. Priorité à Ids.cs pour construire le catalogue de produits
            var idsFile = files.FirstOrDefault(f => Path.GetFileName(f).Equals("Ids.cs", StringComparison.OrdinalIgnoreCase));
            if (idsFile != null)
            {
                string name = Path.GetFileName(idsFile);

                try
                {
                    string idsCode = File.ReadAllText(idsFile);
                    ParseProducts(idsCode, productsCatalog);

                    aggregatedData.Logs.Add(new AnalysisLogEntry
                    {
                        FileName = name,
                        Status = $"{productsCatalog.Count} products extracted"
                    });
                }
                catch (Exception ex)
                {
                    aggregatedData.Logs.Add(new AnalysisLogEntry
                    {
                        FileName = name,
                        Status = $"Error: {ex.Message}"
                    });
                }

                files.Remove(idsFile);
            }

            // 2. Traitement prioritaire de Costs.cs
            var costsFile = files.FirstOrDefault(f => Path.GetFileName(f).Equals("Costs.cs", StringComparison.OrdinalIgnoreCase));
            if (costsFile != null)
            {
                string name = Path.GetFileName(costsFile);

                try
                {
                    string costsCode = File.ReadAllText(costsFile);
                    ParseCosts(costsCode, costsCatalog);


                    // 1.0.95
                    // =========================================================================
                    // Création directe des MaintenanceDepot à partir des coûts trouvés dans Costs.cs
                    // =========================================================================
                    var depotConfigs = new[]
                    {
                        (Id: "MaintenanceDepotT0", Name: "Maintenance depot (early)", Next: "MaintenanceDepotT1", Prefab: "Assets/Base/Buildings/Maintenance/MaintenanceDepotT0.prefab"),
                        (Id: "MaintenanceDepotT1", Name: "Maintenance depot I",       Next: "MaintenanceDepotT2", Prefab: "Assets/Base/Buildings/Maintenance/MaintenanceDepotT1.prefab"),
                        (Id: "MaintenanceDepotT2", Name: "Maintenance depot II",      Next: "MaintenanceDepotT3", Prefab: "Assets/Base/Buildings/Maintenance/MaintenanceDepotT2.prefab"),
                        (Id: "MaintenanceDepotT3", Name: "Maintenance depot III",     Next: (string?)null,        Prefab: "Assets/Base/Buildings/Maintenance/MaintenanceDepotT3.prefab")
                    };

                    foreach (var dep in depotConfigs)
                    {
                        // Vérifie que la définition existe bien dans costsCatalog (Costs.cs)
                        if (costsCatalog.TryGetValue(dep.Id, out var costInfo))
                        {
                            var depotMachine = new MachineModel
                            {
                                VariableName = dep.Id,
                                Id = dep.Id,
                                Name = dep.Name,
                                Description = "Provides maintenance for vehicles and buildings.",
                                SourceFile = name,
                                IconOrPrefab = dep.Prefab,
                                Workers = costInfo.Workers,
                                Maintenance = costInfo.Maintenance,
                                ConstructionCost = costInfo.Materials
                                    .Select(mat => new CostItem { Quantity = mat.Quantity, ProductId = mat.ProductId })
                                    .ToList(),
                                NextTierId = dep.Next
                            };

                            aggregatedData.Machines.Add(depotMachine);
                        }
                    }



                    aggregatedData.Logs.Add(new AnalysisLogEntry
                    {
                        FileName = name,
                        Status = $"{costsCatalog.Count} machine costs extracted"
                    });
                }
                catch (Exception ex)
                {
                    aggregatedData.Logs.Add(new AnalysisLogEntry
                    {
                        FileName = name,
                        Status = $"Error: {ex.Message}"
                    });
                }

                files.Remove(costsFile);
            }

            // 3. Application de la couleur de repli (resources.json)
            foreach (var product in productsCatalog.Values)
            {
                if (string.IsNullOrEmpty(product.Color))
                {
                    string normalizedKey = NormalizeId(product.Id);
                    if (fallbackColors.TryGetValue(normalizedKey, out var fallbackColor))
                    {
                        product.Color = fallbackColor;
                        product.IsFallbackColor = true;
                    }
                }
            }

            aggregatedData.Products = productsCatalog.Values.OrderBy(p => p.Name).ToList();

            // 4. Traitement de tous les autres fichiers sources (Machines & Recettes)
            foreach (var file in files)
            {
                string fileName = Path.GetFileName(file);

                try
                {
                    string code = File.ReadAllText(file);
                    int prevMachinesCount = aggregatedData.Machines.Count;
                    int prevRecipesCount = aggregatedData.Recipes.Count;

                    ParseSourceCode(code, aggregatedData, productsCatalog, costsCatalog, fileName);

                    int fileMachines = aggregatedData.Machines.Count - prevMachinesCount;
                    int fileRecipes = aggregatedData.Recipes.Count - prevRecipesCount;

                    aggregatedData.Logs.Add(new AnalysisLogEntry
                    {
                        FileName = fileName,
                        MachinesCount = fileMachines,
                        RecipesCount = fileRecipes,
                        Status = "OK"
                    });
                }
                catch (Exception ex)
                {
                    aggregatedData.Logs.Add(new AnalysisLogEntry
                    {
                        FileName = fileName,
                        Status = $"Error: {ex.Message}"
                    });
                }
            }

            // Post-traitement : Résolution des recettes sans .BindTo() standard
            foreach (var recipe in aggregatedData.Recipes)
            {
                if (recipe.MachineBindings.Count == 0)
                {
                    // 1. Tours de refroidissement (Cooling towers)
                    if (recipe.RecipeId.StartsWith("Steam") && recipe.RecipeId.Contains("Condensation"))
                    {
                        string targetTower = recipe.RecipeId.EndsWith("T2") ? "CoolingTowerT2" : "CoolingTowerT1";
                        recipe.MachineBindings.Add(new MachineBinding
                        {
                            MachineId = targetTower,
                            DurationSeconde = "20",
                            OutputMultiplier = 1
                        });
                    }
                    // 2. Déversement liquide dans l'océan (Waste dump)
                    else if (recipe.RecipeId.EndsWith("Dumping"))
                    {
                        recipe.MachineBindings.Add(new MachineBinding
                        {
                            MachineId = "WasteDump",
                            DurationSeconde = "10",
                            OutputMultiplier = 1
                        });
                    }
                }
            }


            //// 1.0.95
            // =========================================================================
            // Génération explicite des recettes de maintenance (maintenancedepot.txt)
            // =========================================================================
            var maintenanceRecipesConfig = new[]
            {
                // 1. Maintenance T1 dans MaintenanceDepotT0
                new {
                    Id = "MaintenanceT0Recipe",
                    MachineId = "MaintenanceDepotT0",
                    Duration = "30",
                    Inputs = new[] { (Qty: 6.0, Prod: "MechanicalParts"), (Qty: 3.0, Prod: "Electronics") },
                    OutputQty = 110.0,
                    OutputProd = "MaintenanceT1"
                },
                // 2. Maintenance T1 dans MaintenanceDepotT1
                new {
                    Id = "MaintenanceT1Recipe",
                    MachineId = "MaintenanceDepotT1",
                    Duration = "20",
                    Inputs = new[] { (Qty: 8.0, Prod: "MechanicalParts"), (Qty: 4.0, Prod: "Electronics") },
                    OutputQty = 160.0,
                    OutputProd = "MaintenanceT1"
                },
                // 3. Maintenance T2 dans MaintenanceDepotT2
                new {
                    Id = "MaintenanceT2Recipe",
                    MachineId = "MaintenanceDepotT2",
                    Duration = "20",
                    Inputs = new[] { (Qty: 6.0, Prod: "MechanicalParts"), (Qty: 4.0, Prod: "Electronics2") },
                    OutputQty = 160.0,
                    OutputProd = "MaintenanceT2"
                },
                // 4. Maintenance T3 dans MaintenanceDepotT3
                new {
                    Id = "MaintenanceT3Recipe",
                    MachineId = "MaintenanceDepotT3",
                    Duration = "20",
                    Inputs = new[] { (Qty: 3.0, Prod: "MechanicalParts"), (Qty: 2.0, Prod: "Electronics3") },
                    OutputQty = 80.0,
                    OutputProd = "MaintenanceT3"
                }
            };

            foreach (var cfg in maintenanceRecipesConfig)
            {
                // Évite d'ajouter la recette en double si elle existe déjà
                if (!aggregatedData.Recipes.Any(r => r.RecipeId == cfg.Id))
                {
                    var rec = new RecipeModel
                    {
                        RecipeId = cfg.Id,
                        SourceFile = "Costs.cs"
                    };

                    // Ingrédients (Inputs)
                    foreach (var input in cfg.Inputs)
                    {
                        rec.Inputs.Add(CreateRecipeItem(input.Qty, input.Prod, productsCatalog));
                    }

                    // Produit fini (Output)
                    rec.Outputs.Add(CreateRecipeItem(cfg.OutputQty, cfg.OutputProd, productsCatalog));

                    // Liaison machine avec durée
                    rec.MachineBindings.Add(new MachineBinding
                    {
                        MachineId = cfg.MachineId,
                        DurationSeconde = cfg.Duration,
                        OutputMultiplier = 1
                    });

                    aggregatedData.Recipes.Add(rec);
                }
            }



            return aggregatedData;
        }


        private Dictionary<string, string> LoadFallbackColors(string selectedFolder)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string pathInApp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resources.json");
            string pathInFolder = Path.Combine(selectedFolder, "resources.json");

            string targetPath = File.Exists(pathInApp) ? pathInApp : (File.Exists(pathInFolder) ? pathInFolder : string.Empty);

            if (!string.IsNullOrEmpty(targetPath))
            {
                try
                {
                    string json = File.ReadAllText(targetPath);
                    var items = JsonSerializer.Deserialize<List<ResourceFallbackItem>>(json);
                    if (items != null)
                    {
                        foreach (var item in items)
                        {
                            if (!string.IsNullOrEmpty(item.Color))
                            {
                                dict[NormalizeId(item.Id)] = item.Color;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            return dict;
        }


        private static string NormalizeId(string id)
        {
            if (string.IsNullOrEmpty(id)) return string.Empty;

            string normalized = id.ToLowerInvariant().Replace("_", "").Replace("-", "");
            if (normalized.EndsWith("iv")) normalized = normalized[..^2] + "4";
            else if (normalized.EndsWith("iii")) normalized = normalized[..^3] + "3";
            else if (normalized.EndsWith("ii")) normalized = normalized[..^2] + "2";
            else if (normalized.EndsWith("i")) normalized = normalized[..^1] + "1";

            return normalized;
        }

        private static string ConvertColorToHex(long colorInt)
        {
            if (colorInt <= 0) return string.Empty;
            return $"#{(colorInt & 0xFFFFFF):X6}";
        }


        private void ParseProducts(string code, Dictionary<string, ProductInfo> catalog)
        {
            var regex = new Regex(@"(\w+)\s*=\s*ProductBuilder\.(Loose|Fluid|Unit|Molten|Virtual)\s*\(([\s\S]*?)\);", RegexOptions.Multiline);
            var matches = regex.Matches(code);

            foreach (Match match in matches)
            {
                string varId = match.Groups[1].Value.Trim();
                string builderType = match.Groups[2].Value.Trim();
                string args = match.Groups[3].Value;

                var product = new ProductInfo
                {
                    Id = varId,
                    TransportType = builderType switch
                    {
                        "Loose" => "Loose",
                        "Unit" => "Flat",
                        "Fluid" => "Pipe",
                        "Molten" => "Pipe",
                        "Virtual" => "Virtual",
                        _ => builderType
                    }
                };


                // 1. Recherche de l'icône explicite (.svg ou .png)
                var iconMatch = Regex.Match(args, @"\""([^\""]+\.(?:svg|png))\""");
                
                if (iconMatch.Success)
                {
                    product.IconPath = iconMatch.Groups[1].Value;
                    product.IsFallbackIcon = false;
                }
                else
                {
                    product.IconPath = $"Assets/Base/Products/Icons/{varId}.svg";
                    product.IsFallbackIcon = true;
                }



                // 1.0.92
                // 2. Recherche du nom lisible : limité strictement aux 3 premiers arguments
                // On découpe les arguments par virgule en ignorant les chaînes internes
                var argParts = args.Split(',');
                string? resolvedName = null;

                int limit = Math.Min(3, argParts.Length);
                for (int i = 0; i < limit; i++)
                {
                    var strMatch = Regex.Match(argParts[i], @"\""([^\""]+)\""");
                    if (strMatch.Success)
                    {
                        string candidate = strMatch.Groups[1].Value.Trim();

                        // On évite les assets et l'identifiant interne brut (varId)
                        if (!candidate.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) &&
                            !candidate.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
                            !candidate.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) &&
                            !candidate.Equals("unit product", StringComparison.OrdinalIgnoreCase) &&
                            !candidate.Equals("loose product", StringComparison.OrdinalIgnoreCase) &&
                            !candidate.Equals(varId, StringComparison.OrdinalIgnoreCase))
                        {
                            resolvedName = candidate;
                            break;
                        }
                    }
                }

                // Si aucun nom distinct n'a été trouvé dans les 3 premiers arguments, repli sur varId
                product.Name = resolvedName ?? varId;



                // 3. Couleur native C#
                var colorMatch = Regex.Match(args, @"(?<![A-Za-z0-9_])([1-9][0-9]{6,8})(?![A-Za-z0-9_])");
                
                if (colorMatch.Success && long.TryParse(colorMatch.Groups[1].Value, out long colorVal))
                {
                    product.Color = ConvertColorToHex(colorVal);
                    product.IsFallbackColor = false;
                }

                catalog[varId] = product;
            }
        }


        // Extrait les matériaux (CP, CP2, Steel, Product(...) etc.), la maintenance et les ouvriers
        private void ParseCosts(string code, Dictionary<string, ParsedMachineCost> costsCatalog)
        {
            // Cibler le bloc Machines dans Costs.cs
            //var machinesClassMatch = Regex.Match(code, @"class\s+Machines\s*\{([\s\S]*?)\n\s*\}");
            //string content = machinesClassMatch.Success ? machinesClassMatch.Groups[1].Value : code;


            // 1.0.91
            // Cibler à la fois les classes Machines et Buildings dans Costs.cs
            var costBlocks = Regex.Matches(code, @"class\s+(?:Machines|Buildings)\s*\{([\s\S]*?)\n\s*\}");
            string content = costBlocks.Count > 0
                ? string.Join("\n", costBlocks.Select(b => b.Groups[1].Value))
                : code;


            // Découper chaque déclaration de coût (ex: public static EntityCostsTpl Nom => ...;)
            var declMatches = Regex.Matches(content, @"public\s+static\s+(?:readonly\s+)?EntityCostsTpl\s+(\w+)\s*=>\s*([^;]+);");
            
            foreach (Match m in declMatches)
            {
                string costName = m.Groups[1].Value.Trim();
                string body = m.Groups[2].Value.Trim();

                var costInfo = new ParsedMachineCost();

                // 1. Workers
                var wMatch = Regex.Match(body, @"\.Workers\((\d+)\)");
                if (wMatch.Success) costInfo.Workers = int.Parse(wMatch.Groups[1].Value);

                // 2. Maintenance (T1, T2, T3, T1Early) -> convertie en CostItem
                var maintMatch = Regex.Match(body, @"\.Maintenance(T1Early|T1|T2|T3)\((?:\(Fix32\))?([0-9\.]+)\)");
                if (maintMatch.Success)
                {
                    string tier = maintMatch.Groups[1].Value.Replace("Early", ""); // "T1", "T2", "T3"
                    if (double.TryParse(maintMatch.Groups[2].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double rawVal))
                    {
                        costInfo.Maintenance.Add(new CostItem
                        {
                            //Quantity = (int)Math.Round(rawVal),
                            Quantity = rawVal,
                            ProductId = $"Maintenance{tier}" // Ex: "MaintenanceT1", "MaintenanceT2"
                        });
                    }
                }

                // 3. Matériaux de construction
                // Raccourcis CP, CP2, CP3, CP4
                var cpMatches = Regex.Matches(body, @"\.(CP[2-4]?)\((\d+)\)");
                foreach (Match cp in cpMatches)
                {
                    string cpType = cp.Groups[1].Value;
                    int qty = int.Parse(cp.Groups[2].Value);
                    string prodId = cpType switch
                    {
                        "CP" => "ConstructionParts",
                        "CP2" => "ConstructionParts2",
                        "CP3" => "ConstructionParts3",
                        "CP4" => "ConstructionParts4",
                        _ => cpType
                    };
                    costInfo.Materials.Add(new CostItem { Quantity = qty, ProductId = prodId });
                }

                // Matériaux standards spécifiques .Steel(20), .Concrete(40), .Electronics(20)...
                var stdMatMatches = Regex.Matches(body, @"\.(Steel|Concrete|Iron|Copper|Electronics|Electronics2|Electronics3)\((\d+)\)");
                foreach (Match sm in stdMatMatches)
                {
                    // CoolingTowerT1, CoolingTowerT2 et SmokeStackLarge, le produit utilisé est "ProductId": "Concrete".
                    // Or, dans le catalogue Products, l'identifiant exact est "ConcreteSlab" (Concrete n'existe pas).   
                    string matId = sm.Groups[1].Value == "Concrete" ? "ConcreteSlab" : sm.Groups[1].Value;

                    costInfo.Materials.Add(new CostItem
                    {
                        ProductId = matId,
                        Quantity = int.Parse(sm.Groups[2].Value)
                    });
                }

                // Format générique .Product(120, Ids.Products.SolarCell)
                var genProdMatches = Regex.Matches(body, @"\.Product\((\d+),\s*Ids\.Products\.(\w+)\)");
                foreach (Match gp in genProdMatches)
                {
                    costInfo.Materials.Add(new CostItem
                    {
                        Quantity = int.Parse(gp.Groups[1].Value),
                        ProductId = gp.Groups[2].Value
                    });
                }

                costsCatalog[costName] = costInfo;
            }
        }



        private void ParseSourceCode(
            string code, ExtractedData data,
            Dictionary<string, ProductInfo> productsCatalog,
            Dictionary<string, ParsedMachineCost> costsCatalog,
            string sourceFileName)
        {
            SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
            var root = tree.GetRoot();

            var localMachines = new List<MachineModel>();
            var machineVarMap = new Dictionary<string, MachineModel>();

            var descVars = new Dictionary<string, string>();
            // Dictionnaire des variables de quantité (ex: quantity = 1)
            var numVars = new Dictionary<string, double>();
            string baseName = "Machine";


            // =========================================================================
            // Support spécifique pour les générateurs (PowerGeneratorsData.cs)
            // =========================================================================
            var powerConstants = new Dictionary<string, int>();
            var constMatches = Regex.Matches(code, @"(\w+)\s*=\s*(\d+)\.(?:Kw|KwMech|Mw|MwMech)\(\);");
            foreach (Match m in constMatches)
            {
                powerConstants[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            }

            // Extraction des générateurs ElectricityGeneratorFromMechPowerProto
            var genMatches = Regex.Matches(code,
                @"ElectricityGeneratorFromMechPowerProto\s+(\w+)\s*=\s*registrator\.PrototypesDb\.Add\s*\(\s*new\s+ElectricityGeneratorFromMechPowerProto\s*\(\s*Ids\.Machines\.(\w+),\s*Proto\.CreateStr\([^,]+,\s*""([^""]+)""(?:,\s*""([^""]*)"")?\).*?MECH_GEN_(\w+)_MAX_INPUT.*?MECH_GEN_(\w+)_MAX_OUTPUT",
                RegexOptions.Singleline);

            foreach (Match m in genMatches)
            {
                string varName = m.Groups[1].Value;
                string machineId = m.Groups[2].Value;
                string machineName = m.Groups[3].Value;
                string machineDesc = m.Groups[4].Value;
                string inputKey = $"MECH_GEN_{m.Groups[5].Value}_MAX_INPUT";
                string outputKey = $"MECH_GEN_{m.Groups[6].Value}_MAX_OUTPUT";

                // 1. Déclaration de la machine
                var machine = new MachineModel
                {
                    VariableName = varName,
                    Id = machineId,
                    Name = machineName,
                    Description = machineDesc,
                    SourceFile = sourceFileName,
                    IconOrPrefab = machineId.Contains("T2")
                        ? "Assets/Base/Machines/PowerPlant/GeneratorT2.prefab"
                        : "Assets/Base/Machines/PowerPlant/Generator.prefab"
                };

                // Coût depuis costsCatalog si présent
                if (costsCatalog.TryGetValue(machineId, out var costInfo))
                {
                    machine.Workers = costInfo.Workers;
                    machine.Maintenance = costInfo.Maintenance;
                    machine.ConstructionCost = costInfo.Materials
                        .Select(mat => new CostItem { Quantity = mat.Quantity, ProductId = mat.ProductId })
                        .ToList();
                }

                machineVarMap[varName] = machine;
                localMachines.Add(machine);

                // 2. Création de la pseudo-recette (conversion Puissance Mécanique -> Électricité)
                int inPower = powerConstants.TryGetValue(inputKey, out var pIn) ? pIn : 0;
                int outPower = powerConstants.TryGetValue(outputKey, out var pOut) ? pOut : 0;

                var genRecipe = new RecipeModel
                {
                    RecipeId = $"{machineId}_Generation",
                    SourceFile = sourceFileName
                };

                var inputItem = new RecipeItem
                {
                    Quantity = inPower,
                    ProductId = "MechanicalPower",
                    ProductName = "Mechanical Power",
                    TransportType = "Shaft"
                };
                if (productsCatalog.TryGetValue("MechanicalPower", out var pMech))
                {
                    inputItem.ProductName = pMech.Name;
                    inputItem.Color = pMech.Color;
                    inputItem.IconPath = pMech.IconPath;
                }
                genRecipe.Inputs.Add(inputItem);

                var outputItem = new RecipeItem
                {
                    Quantity = outPower,
                    ProductId = "Electricity",
                    ProductName = "Electricity",
                    TransportType = "Virtual"
                };
                if (productsCatalog.TryGetValue("Electricity", out var pElec))
                {
                    outputItem.ProductName = pElec.Name;
                    outputItem.Color = pElec.Color;
                    outputItem.IconPath = pElec.IconPath;
                }
                genRecipe.Outputs.Add(outputItem);

                genRecipe.MachineBindings.Add(new MachineBinding
                {
                    MachineId = machineId,
                    DurationSeconde = "60",
                    OutputMultiplier = 1
                });

                data.Recipes.Add(genRecipe);
            }


            // 1. Textes et variables locales (Loc.Str et double quantity)
            foreach (var localDecl in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
            {
                var text = localDecl.ToString();
                if (text.Contains("__name"))
                {
                    //var match = Regex.Match(text, @"\""([^\""]+)\""");
                    //if (match.Success) baseName = match.Groups[1].Value;

                    // Récupère toutes les chaînes entre guillemets dans Loc.Str("cle__name", "Nom Réel", ...)
                    var strMatches = Regex.Matches(text, @"\""([^\""]*)\""");
                    if (strMatches.Count >= 2)
                    {
                        // Le 2e argument est le nom lisible (ex: "Assembly")
                        baseName = strMatches[1].Groups[1].Value;
                    }
                    else if (strMatches.Count == 1)
                    {
                        baseName = strMatches[0].Groups[1].Value.Replace("__name", "").Trim();
                    }
                }


                foreach (var variable in localDecl.Declaration.Variables)
                {
                    if (variable.Initializer != null)
                    {
                        string initVal = variable.Initializer.Value.ToString().Trim();

                        // Capture Loc.Str
                        if (initVal.Contains("Loc.Str"))
                        {
                            var matches = Regex.Matches(initVal, @"\""([^\""]*)\""");
                            if (matches.Count >= 2)
                            {
                                descVars[variable.Identifier.Text] = matches[1].Groups[1].Value;
                            }
                        }
                        // Capture des variables entières (ex: int quantity = 1; int quantity2 = 2;)
                        //else if (int.TryParse(initVal, out int parsedInt))
                        //{
                        //    intVars[variable.Identifier.Text] = parsedInt;
                        //}
                        // Capture des variables numériques (ex: int quantity = 1; ou double quantity = 1.5;)
                        else if (double.TryParse(initVal, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double parsedVal))
                        {
                            numVars[variable.Identifier.Text] = parsedVal;
                        }


                    }

                }

            }


            // 2. Extraction des machines
            foreach (var localDecl in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
            {
                var declStr = localDecl.ToString();
                if (declStr.Contains("MachineProtoBuilder.Start"))
                {
                    var variable = localDecl.Declaration.Variables.FirstOrDefault();
                    if (variable == null) continue;

                    string varName = variable.Identifier.Text;

                    var machine = new MachineModel
                    {
                        VariableName = varName,
                        SourceFile = sourceFileName
                    };


                    // Extraction et conversion en kW (int)
                    // Gère .SetElectricityConsumption(Electricity.FromKw(500)), 200.Kw(), 1.5.Mw(), 2.Mw(), etc.
                    var elecMatch = Regex.Match(declStr, @"SetElectricityConsumption\(\s*(?:Electricity\.FromKw\((\d+)\)|([0-9\.]+)\.(Kw|Mw)\(\))\s*\)", RegexOptions.IgnoreCase);
                    if (elecMatch.Success)
                    {
                        if (elecMatch.Groups[1].Success && int.TryParse(elecMatch.Groups[1].Value, out int fromKw))
                        {
                            machine.ElectricityConsumptionKW = fromKw;
                        }
                        else if (double.TryParse(elecMatch.Groups[2].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double val))
                        {
                            string unit = elecMatch.Groups[3].Value.ToUpperInvariant();
                            if (unit == "MW")
                            {
                                machine.ElectricityConsumptionKW = (int)Math.Round(val * 1000); // 1.5 MW -> 1500 kW
                            }
                            else
                            {
                                machine.ElectricityConsumptionKW = (int)Math.Round(val);
                            }
                        }
                    }
                    //else
                    //{
                    //    // Recherche alternative plus permissive si la syntaxe varie
                    //    var genericElecMatch = Regex.Match(declStr, @"SetElectricityConsumption\(([^)]+)\)");
                    //    if (genericElecMatch.Success)
                    //    {
                    //        string raw = genericElecMatch.Groups[1].Value.Trim();
                    //        // Nettoyage rapide si c'est une valeur simple
                    //        machine.ElectricityConsumption = raw.Replace("Electricity.", "").Replace("()", "");
                    //    }
                    //}


                    // Nom
                    //var nameMatch = Regex.Match(declStr, @"Start\(\$""\{locStr\}\s*([^""]+)""");
                    //if (nameMatch.Success)
                    //{
                    //    machine.Name = $"{baseName} {nameMatch.Groups[1].Value.Trim()}";
                    //}
                    //else
                    //{
                    //    var fallbackNameMatch = Regex.Match(declStr, @"Start\([""']([^""']+)[""']");
                    //    machine.Name = fallbackNameMatch.Success ? fallbackNameMatch.Groups[1].Value : varName;
                    //}

                    // Nom
                    // Nom (Gère : $"{locStr} V".AsLoc(), Start("Nom", ...), etc.)
                    var nameMatch = Regex.Match(declStr, @"Start\(\s*(?:\$""\{locStr\}\s*([^""]+)""(?:\.AsLoc\(\))?|[""']([^""']+)[""'])");
                    if (nameMatch.Success)
                    {
                        if (nameMatch.Groups[1].Success)
                        {
                            string suffix = nameMatch.Groups[1].Value.Trim();
                            machine.Name = $"{baseName} {suffix}".Trim();
                        }
                        else
                        {
                            machine.Name = nameMatch.Groups[2].Value.Trim();
                        }
                    }
                    else
                    {
                        machine.Name = varName;
                    }

                    // Nettoyage de secours si un tag "__name" subsiste
                    if (machine.Name.Contains("__name"))
                    {
                        machine.Name = Regex.Replace(machine.Name, @"\w+__name\s*", "Assembly ").Trim();
                    }


                    // ID
                    var idMatch = Regex.Match(declStr, @"Ids\.Machines\.(\w+)");
                    if (idMatch.Success) machine.Id = idMatch.Groups[1].Value;


                    // Prefab / Icône
                    var prefabMatch = Regex.Match(declStr, @"SetPrefabPath\([""']([^""']+)[""']\)");
                    if (prefabMatch.Success) machine.IconOrPrefab = prefabMatch.Groups[1].Value;
                    else
                    {
                        var iconMatch = Regex.Match(declStr, @"SetIcon\([""']([^""']+)[""']\)");
                        if (iconMatch.Success) machine.IconOrPrefab = iconMatch.Groups[1].Value;
                    }


                    // Description
                    var descMatch = Regex.Match(declStr, @"Description\(([^)]+)\)");
                    if (descMatch.Success)
                    {
                        string descArg = descMatch.Groups[1].Value.Trim();
                        if (descVars.TryGetValue(descArg, out var resolvedDesc))
                        {
                            machine.Description = resolvedDesc;
                        }
                        else
                        {
                            var literalMatch = Regex.Match(descArg, @"\""([^\""]+)\""");
                            if (literalMatch.Success) machine.Description = literalMatch.Groups[1].Value;
                        }
                    }


                    // Extraction du coût et du nombre de Workers
                    // Ex: .SetCost(Costs.Machines.AssemblyRoboticT1) ou .SetCost(Costs.Machines.Mixer)
                    var costMatch = Regex.Match(declStr, @"SetCost\(\s*Costs\.Machines\.(\w+)");
                    if (costMatch.Success)
                    {
                        string costKey = costMatch.Groups[1].Value;
                        if (costsCatalog.TryGetValue(costKey, out var costInfo))
                        {
                            machine.Workers = costInfo.Workers;
                            machine.Maintenance = costInfo.Maintenance
                                .Select(m => new CostItem { Quantity = m.Quantity, ProductId = m.ProductId })
                                .ToList();
                            machine.ConstructionCost = costInfo.Materials
                                .Select(m => new CostItem { Quantity = m.Quantity, ProductId = m.ProductId })
                                .ToList();
                        }
                    }



                    machineVarMap[varName] = machine;
                    localMachines.Add(machine);
                }
            }

            // DOUBLON
            // Si une variable réassigne ou finalise une machine existante :
            // MachineProto machineProto = machineProtoBuilderStateBase.SetLayout(...).SetPrefabPath("...").BuildAndAdd();
            //foreach (var localDecl in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
            //{
            //    string declType = localDecl.Declaration.Type.ToString();
            //    string declStr = localDecl.ToString();

            //    if (declType.Contains("MachineProto") && !declStr.Contains("MachineProtoBuilder.Start"))
            //    {
            //        foreach (var variable in localDecl.Declaration.Variables)
            //        {
            //            string vName = variable.Identifier.Text;
            //            string initStr = variable.Initializer?.Value.ToString() ?? "";

            //            // Recherche si l'initialisation provient d'une variable builder connue (ex: machineProtoBuilderStateBase)
            //            var sourceBuilder = machineVarMap.Keys.FirstOrDefault(k => initStr.Contains(k));
            //            if (sourceBuilder != null)
            //            {
            //                var targetMachine = machineVarMap[sourceBuilder];
            //                machineVarMap[vName] = targetMachine;

            //                // Récupère le prefab sur la 2e instruction s'il n'était pas sur la 1ère
            //                if (string.IsNullOrEmpty(targetMachine.IconOrPrefab))
            //                {
            //                    var pfbMatch = Regex.Match(declStr, @"SetPrefabPath\([""']([^""']+)[""']\)");
            //                    if (pfbMatch.Success) targetMachine.IconOrPrefab = pfbMatch.Groups[1].Value;
            //                }
            //            }
            //        }
            //    }
            //}



            // =========================================================================
            // 2b. Extraction des métadonnées (Proto.CreateStr, Loc.Str) et des prototypes directs
            // =========================================================================

            var protoNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var protoDescriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // A. Dictionnaire de résolution des variables locales d'ID (ex: StaticEntityProto.ID id = Ids.Machines.SolarPanel;)
            var idVarMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var idDeclMatches = Regex.Matches(code, @"(\w+)\s*=\s*Ids\.Machines\.(\w+);");
            foreach (Match m in idDeclMatches)
            {
                idVarMap[m.Groups[1].Value] = m.Groups[2].Value; // "id" -> "SolarPanel", "id2" -> "SolarPanelMono"
            }

            // B. Extraction des descriptions déclarées via Loc.Str / Loc.Str1 (ex: Ids.Machines.SolarPanelMono... + "__desc")
            var locDescMatches = Regex.Matches(code,
                @"Loc\.Str(?:1)?\(\s*(?:Ids\.Machines\.)?(\w+)(?:\.ToString\(\)|\.Value)?\s*\+\s*""__desc""\s*,\s*""([^""]+)""");
            foreach (Match m in locDescMatches)
            {
                protoDescriptions[m.Groups[1].Value] = m.Groups[2].Value;
            }

            // C. Extraction des noms et descriptions via Proto.CreateStr ou Proto.CreateStrFormatDesc1
            // Gère à la fois Ids.Machines.ID et les variables locales résolues (ex: Proto.CreateStr(id, "Solar panel", ...))
            var protoStrMatches = Regex.Matches(code,
                @"Proto\.(?:CreateStr|CreateStrFormatDesc1)\(\s*(?:Ids\.Machines\.)?(\w+)\s*,\s*""([^""]+)""(?:,\s*""([^""]*)"")?");
            foreach (Match m in protoStrMatches)
            {
                string rawId = m.Groups[1].Value;
                string pId = idVarMap.TryGetValue(rawId, out var mappedId) ? mappedId : rawId;
                string pName = m.Groups[2].Value;

                protoNames[pId] = pName;

                if (m.Groups[3].Success && !string.IsNullOrWhiteSpace(m.Groups[3].Value))
                {
                    protoDescriptions[pId] = m.Groups[3].Value;
                }
            }

            // C2. Extraction des noms déclarés via des builders alternatifs :
            // Ex: WellPumpProtoBuilder.Start("Oil pump", ..., Ids.Machines.OilPump)
            // Ou: wellInjectionPumpProtoBuilder.Start("Gas injection pump", Ids.Machines.GasInjectionPump)
            var builderStartMatches = Regex.Matches(code,
                @"\.Start\(\s*""([^""]+)""[\s\S]*?Ids\.Machines\.(\w+)");
            foreach (Match m in builderStartMatches)
            {
                string bName = m.Groups[1].Value.Trim();
                string bId = m.Groups[2].Value.Trim();
                if (!protoNames.ContainsKey(bId))
                {
                    protoNames[bId] = bName;
                }
            }

            // Extraction de la description Description("...", ...) si présente après .Start
            var builderDescMatches = Regex.Matches(code,
                @"Ids\.Machines\.(\w+)[\s\S]*?\.Description\(\s*""([^""]+)""");
            foreach (Match m in builderDescMatches)
            {
                string bId = m.Groups[1].Value.Trim();
                string bDesc = m.Groups[2].Value.Trim();
                if (!protoDescriptions.ContainsKey(bId))
                {
                    protoDescriptions[bId] = bDesc;
                }
            }


            // D. Extraction et enregistrement de chaque machine référencée par Ids.Machines dans le fichier
            var allMachineIdMatches = Regex.Matches(code, @"Ids\.Machines\.(\w+)");
            var distinctMachineIds = allMachineIdMatches.Select(m => m.Groups[1].Value).Distinct().ToList();

            foreach (string mId in distinctMachineIds)
            {
                // Vérifier si la machine n'a pas déjà été créée (par MachineProtoBuilder ou PowerGenerators)
                var existing = localMachines.FirstOrDefault(m => m.Id == mId) ?? data.Machines.FirstOrDefault(m => m.Id == mId);
                if (existing != null)
                {
                    // Si le nom était resté l'ID brut ou __desc, on lui applique son vrai nom
                    if (protoNames.TryGetValue(mId, out var rName)) existing.Name = rName;
                    if (string.IsNullOrEmpty(existing.Description) && protoDescriptions.TryGetValue(mId, out var rDesc)) existing.Description = rDesc;
                    continue;
                }

                string displayName = protoNames.TryGetValue(mId, out var resolvedName) ? resolvedName : mId;
                string displayDesc = protoDescriptions.TryGetValue(mId, out var resolvedDesc) ? resolvedDesc : string.Empty;

                var newMachine = new MachineModel
                {
                    VariableName = mId,
                    Id = mId,
                    Name = displayName,
                    Description = displayDesc,
                    SourceFile = sourceFileName
                };

                // Prefab / Icône
                var pfbMatch = Regex.Match(code, $@"(?:{mId}|new\s+\w+Proto)[\s\S]*?\""([^\""]+\.prefab)\""");
                if (pfbMatch.Success)
                {
                    newMachine.IconOrPrefab = pfbMatch.Groups[1].Value;
                }

                // Coûts depuis costsCatalog
                string costKey = mId;

                // WasteDump n existe pas dans Costs.Machines, mais WasteWaterPump existe et a le même coût
                if (mId == "WasteDump") costKey = "WasteWaterPump";

                if (costsCatalog.TryGetValue(costKey, out var cInfo) ||
                    costsCatalog.TryGetValue(mId.Replace("T1", "").Replace("Large", ""), out cInfo) ||
                    costsCatalog.TryGetValue(mId.Replace("Mono", ""), out cInfo))
                {
                    newMachine.Workers = cInfo.Workers;
                    newMachine.Maintenance = cInfo.Maintenance;
                    newMachine.ConstructionCost = cInfo.Materials
                        .Select(mat => new CostItem { Quantity = mat.Quantity, ProductId = mat.ProductId })
                        .ToList();
                }

                // Consommation / production électrique
                var elecMatch = Regex.Match(code, $@"(?:{mId})[\s\S]*?(\d+)\.Kw\(\)");
                if (elecMatch.Success)
                {
                    newMachine.ElectricityConsumptionKW = int.Parse(elecMatch.Groups[1].Value);
                }

                localMachines.Add(newMachine);
                machineVarMap[mId] = newMachine;
            }

            // Associer les variables de variables locales aux machines
            foreach (var kvp in idVarMap)
            {
                var matched = localMachines.FirstOrDefault(m => m.Id == kvp.Value);
                if (matched != null)
                {
                    machineVarMap[kvp.Key] = matched; // Associe "id" -> SolarPanel, "id2" -> SolarPanelMono
                }
            }


            // 1.0.82
            // Résolution des variables de prototypes et générateurs (ex: proto, nextTier, turbines, pompes...)
            foreach (var localDecl in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
            {
                string declCode = localDecl.ToString();



                foreach (var variable in localDecl.Declaration.Variables)
                {
                    string vName = variable.Identifier.Text;
                    string initExpr = variable.Initializer?.Value.ToString() ?? "";
                    if (string.IsNullOrEmpty(initExpr)) continue;

                    MachineModel? target = null;

                    // 1. Référence directe à Ids.Machines.<MachineId>
                    //var mDirect = Regex.Match(initExpr, @"Ids\.Machines\.(\w+)");
                    //if (mDirect.Success)
                    //{
                    //    string mId = mDirect.Groups[1].Value;
                    //    target = localMachines.FirstOrDefault(m => m.Id == mId) ?? data.Machines.FirstOrDefault(m => m.Id == mId);
                    //}


                    // 1.0.83
                    // Si la variable a déjà été enregistrée directement lors du Start (ex: machineProto4)
                    if (machineVarMap.TryGetValue(vName, out var existingVar))
                    {
                        target = existingVar;
                    }

                    // 1. Priorité aux builders chaînés : vérifie si l'expression commence par un builder connu
                    // Ex: machineProto3 = machineProtoBuilderStateBase2.SetAnimationParams... -> target = CasterT2
                    if (target == null)
                    {
                        foreach (var key in machineVarMap.Keys.OrderByDescending(k => k.Length))
                        {
                            if (Regex.IsMatch(initExpr, $@"^\s*{Regex.Escape(key)}\b"))
                            {
                                target = machineVarMap[key];
                                break;
                            }
                        }
                    }

                    // On nettoie les méthodes de copie d'animation pour ne pas capturer un Ids.Machines étranger
                    string cleanedExpr = Regex.Replace(initExpr, @"SetProtoToCopyAnimationsFrom\([^)]*\)", "");

                    // 2. Référence directe à Ids.Machines.<MachineId> (ex: new OceanWaterPumpProto(Ids.Machines.OceanWaterPumpT1))
                    if (target == null)
                    {
                        var mDirect = Regex.Match(cleanedExpr, @"Ids\.Machines\.(\w+)");
                        if (mDirect.Success)
                        {
                            string mId = mDirect.Groups[1].Value;
                            target = localMachines.FirstOrDefault(m => m.Id == mId) ?? data.Machines.FirstOrDefault(m => m.Id == mId);
                        }
                    }

                    // 3. Référence à une variable d'ID connue (ex: id -> DieselGenerator, id2 -> DieselGeneratorT2)
                    if (target == null)
                    {
                        foreach (var kvp in idVarMap)
                        {
                            if (Regex.IsMatch(cleanedExpr, $@"\b{Regex.Escape(kvp.Key)}\b"))
                            {
                                target = localMachines.FirstOrDefault(m => m.Id == kvp.Value) ?? data.Machines.FirstOrDefault(m => m.Id == kvp.Value);
                                if (target != null) break;
                            }
                        }
                    }

                    // 4. Référence à une variable machine déjà enregistrée n'importe où dans l'expression
                    if (target == null)
                    {
                        foreach (var kvp in machineVarMap.OrderByDescending(k => k.Key.Length))
                        {
                            if (Regex.IsMatch(cleanedExpr, $@"\b{Regex.Escape(kvp.Key)}\b"))
                            {
                                target = kvp.Value;
                                break;
                            }
                        }
                    }




                    // 2. Référence à une variable d'ID connue (ex: id -> DieselGenerator, id2 -> DieselGeneratorT2)
                    if (target == null)
                    {
                        foreach (var kvp in idVarMap)
                        {
                            if (Regex.IsMatch(initExpr, $@"\b{Regex.Escape(kvp.Key)}\b"))
                            {
                                target = localMachines.FirstOrDefault(m => m.Id == kvp.Value) ?? data.Machines.FirstOrDefault(m => m.Id == kvp.Value);
                                if (target != null) break;
                            }
                        }
                    }

                    // 3. Référence à une variable machine déjà enregistrée (ex: machineProtoBuilderStateBase)
                    if (target == null)
                    {
                        foreach (var kvp in machineVarMap)
                        {
                            if (Regex.IsMatch(initExpr, $@"\b{Regex.Escape(kvp.Key)}\b"))
                            {
                                target = kvp.Value;
                                break;
                            }
                        }
                    }

                    if (target != null)
                    {
                        machineVarMap[vName] = target;

                        // Extraction du vrai prefab du bâtiment (en ignorant les fichiers sons _Sound.prefab)
                        var pfbMatches = Regex.Matches(declCode, @"\""([^\""]+\.prefab)\""");
                        foreach (Match pm in pfbMatches)
                        {
                            string path = pm.Groups[1].Value;
                            if (!path.Contains("Sound") && !path.Contains("_Sound"))
                            {
                                target.IconOrPrefab = path;
                                break;
                            }
                        }


                        // Correction spécifique pour OceanWaterPumpLarge (évite de réutiliser le prefab T1)
                        if (target.Id == "OceanWaterPumpLarge")
                        {
                            target.IconOrPrefab = "Assets/Base/Machines/Pump/OceanWaterPumpT2.prefab";
                        }

                        // Correction de la puissance : les générateurs, panneaux solaires et le volant d'inertie
                        // ne consomment pas d'électricité sur le réseau
                        if (target.Id.StartsWith("DieselGenerator") ||
                            target.Id.StartsWith("SolarPanel") ||
                            target.Id == "Flywheel")
                        {
                            target.ElectricityConsumptionKW = 0;
                        }


                    }
                }
            }


            // 3. Chaînage des Tiers (SetNextTier)
            foreach (var expr in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var exprStr = expr.ToString();

                if (exprStr.Contains(".SetNextTier(") || exprStr.Contains(".SetNextTierIndirect("))
                {
                    //var match = Regex.Match(exprStr, @"(\w+)\.SetNextTier\((\w+)\)");
                    var match = Regex.Match(exprStr, @"(\w+)\.SetNextTier(?:Indirect)?\((\w+)\)");

                    if (match.Success)
                    {
                        string currentVar = match.Groups[1].Value;
                        string nextVar = match.Groups[2].Value;

                        if (machineVarMap.TryGetValue(currentVar, out var curr) &&
                            machineVarMap.TryGetValue(nextVar, out var next))
                        {
                            curr.NextTierId = next.Id;
                        }
                    }
                }
            }

            data.Machines.AddRange(localMachines);


            // 4. Extraction des variables de durée (locales ET statiques comme DURATION = 20.Seconds())
            var durationVars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // A. Variables statiques assignées dans la classe ou dans le constructeur statique (ex: DURATION = 20.Seconds();)
            //var staticDurationMatches = Regex.Matches(code, @"([A-Za-z0-9_]+)\s*=\s*(?:Duration\.)?([0-9\.]+)\.Seconds\(\);");

            //foreach (Match m in staticDurationMatches)
            //{
            //    durationVars[m.Groups[1].Value] = m.Groups[2].Value; // Enregistre "20"
            //}

            // 1.1.2
            // A. Variables statiques ou champs de classe/fermeture (ex: DURATION = 20.Seconds(); ou locals12.duration = 10.Seconds();)
            // On capture soit le nom direct, soit le membre après le point (ex: "duration" ou "CS_...locals12.duration")
            var assignDurationMatches = Regex.Matches(code, @"([A-Za-z0-9_\.]+)\s*=\s*(?:Duration\.)?([0-9\.]+)\.Seconds\(\);");
            foreach (Match m in assignDurationMatches)
            {
                string fullVarName = m.Groups[1].Value.Trim();
                string seconds = m.Groups[2].Value.Trim();

                // Enregistre le nom complet (ex: CS_0024_003C_003E8__locals12.duration)
                durationVars[fullVarName] = seconds;

                // Enregistre également le membre seul s'il contient un point (ex: "duration")
                if (fullVarName.Contains('.'))
                {
                    string memberName = fullVarName.Split('.').Last();
                    durationVars[memberName] = seconds;
                }
            }



            // B. Déclarations de variables locales (ex: Duration duration = 20.Seconds(); ou FromKeyframes)
            foreach (var localDecl in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
            {
                string declStr = localDecl.ToString();

                if (declStr.Contains("Duration"))
                {
                    foreach (var variable in localDecl.Declaration.Variables)
                    {
                        if (variable.Initializer != null)
                        {
                            string initVal = variable.Initializer.Value.ToString();
                            var secMatch = Regex.Match(initVal, @"([0-9\.]+)\.Seconds\(\)");
                            if (secMatch.Success)
                            {
                                durationVars[variable.Identifier.Text] = secMatch.Groups[1].Value;
                            }
                            else if (initVal.Contains("FromKeyframes"))
                            {
                                var kfMatch = Regex.Match(initVal, @"FromKeyframes\((\d+)\)");
                                if (kfMatch.Success)
                                {
                                    durationVars[variable.Identifier.Text] = kfMatch.Groups[1].Value + "kf";
                                }
                            }
                        }
                    }
                }
            }

            // 5. Extraction unifiée de chaque recette individuelle
            var recipeInvocations = root.DescendantNodes()
                                        .OfType<InvocationExpressionSyntax>()
                                        .Where(i => i.ToString().StartsWith("registrator.RecipeProtoBuilder.Start") ||
                                                    i.ToString().Contains(".RecipeProtoBuilder.Start"));

            foreach (var invocation in recipeInvocations)
            {
                var statement = invocation.AncestorsAndSelf().OfType<StatementSyntax>().FirstOrDefault();
                if (statement == null) continue;

                string stmtStr = statement.ToString();

                var idMatch = Regex.Match(stmtStr, @"RecipeProtoBuilder\.Start\(\s*Ids\.Recipes\.(\w+)\s*\)");
                if (!idMatch.Success) continue;

                string recipeId = idMatch.Groups[1].Value;

                if (data.Recipes.Any(r => r.RecipeId == recipeId)) continue;

                var recipe = new RecipeModel
                {
                    RecipeId = recipeId,
                    SourceFile = sourceFileName
                };

                // On passe désormais intVars à ParseInputsOutputs !
                ParseInputsOutputs(stmtStr, recipe, productsCatalog, numVars);

                // 1.1.3
                // =========================================================================
                // Correctif spécifique Shredder : gestion du flag .EnableRecyclablesOutput()
                // Ces recettes (ShreddingRetiredWaste, ShreddingPolyCells) n'appellent pas .AddOutput(...)
                // mais une méthode interne du jeu qui sort 1x Recyclables
                // =========================================================================
                if (stmtStr.Contains("EnableRecyclablesOutput") && recipe.Outputs.Count == 0)
                {
                    recipe.Outputs.Add(CreateRecipeItem(1.0, "Recyclables", productsCatalog));
                }

                // Capture tout le contenu de BindTo(...) jusqu'à la parenthèse fermante suivie de '.', ';' ou fin de ligne
                var bindMatches = Regex.Matches(stmtStr, @"BindTo\((.+?)\)(?=\s*[\.;]|\s*$)");

                foreach (Match b in bindMatches)
                {
                    // Découpe les arguments séparés par une virgule :
                    // .BindTo(machineProto, 20.Seconds(), 2);
                    // parts[0] = machineProto
                    // parts[1] = 20.Seconds() ou 2 * OilDistillationData.DURATION
                    // parts[2] = 2 (optionnel)
                    string[] parts = b.Groups[1].Value.Split(',');
                    if (parts.Length < 2) continue;

                    string machineVar = parts[0].Trim();
                    string durationExpr = parts[1].Trim();

                    // Lecture du 3e argument (multiplicateur direct OU variable locale)
                    int multiplier = 1;
                    if (parts.Length >= 3)
                    {
                        string rawMult = parts[2].Trim();

                        // Cas 1 : chiffre direct (ex: "2")
                        if (int.TryParse(rawMult, out int parsedMult))
                        {
                            multiplier = parsedMult;
                        }
                        // Cas 2 : variable locale trouvée dans numVars (ex: "multiplier" -> 6)
                        else if (numVars.TryGetValue(rawMult, out double varMult))
                        {
                            multiplier = (int)varMult;
                        }
                        // Cas 3 : extraction de chiffres résiduels si expression complexe
                        else
                        {
                            string multDigits = Regex.Match(rawMult, @"\d+").Value;
                            if (int.TryParse(multDigits, out int digitsVal))
                            {
                                multiplier = digitsVal;
                            }
                        }
                    }

                    // Nettoyage complet des suffixes .Seconds(), parenthèses superflues et espaces
                    durationExpr = Regex.Replace(durationExpr, @"\.?Seconds(?:\(\))?", "", RegexOptions.IgnoreCase)
                                        .Replace("(", "")
                                        .Replace(")", "")
                                        .Trim();

                    // 2. Évaluation de l'expression
                    string duration = EvaluateDurationExpression(durationExpr, durationVars);

                    // Sécurité supplémentaire : s'assurer qu'aucune parenthèse ne persiste dans DurationSeconde
                    duration = duration.Replace("(", "").Replace(")", "").TrimEnd('s').Trim();

                    //string targetMachineId = machineVarMap.TryGetValue(machineVar, out var m) ? m.Id : machineVar;

                    // Résolution robuste de la machine cible (Priorité 1)
                    string targetMachineId;

                    // 1. Résolution prioritaire via le mapping de variables (oceanWaterPumpProto -> OceanWaterPumpT1, etc.)
                    if (machineVarMap.TryGetValue(machineVar, out var m))
                    {
                        targetMachineId = m.Id;
                    }
                    // 2. Vérification par nom de recette si jamais la variable n'a pas été trouvée
                    else if (recipeId.StartsWith("OceanWaterPumpingT2", StringComparison.OrdinalIgnoreCase) ||
                             recipeId.StartsWith("OceanWaterPumping2xT2", StringComparison.OrdinalIgnoreCase))
                    {
                        targetMachineId = "OceanWaterPumpLarge";
                    }
                    else if (recipeId.StartsWith("OceanWaterPumping", StringComparison.OrdinalIgnoreCase))
                    {
                        targetMachineId = "OceanWaterPumpT1";
                    }
                    // 3. Correspondance directe avec une machine connue
                    else if (data.Machines.Any(mac => mac.Id.Equals(machineVar, StringComparison.OrdinalIgnoreCase)))
                    {
                        targetMachineId = data.Machines.First(mac => mac.Id.Equals(machineVar, StringComparison.OrdinalIgnoreCase)).Id;
                    }
                    // 4. Repli sur les machines déclarées dans le fichier
                    else if (localMachines.Count > 0)
                    {
                        if (machineVar.Equals("machine", StringComparison.OrdinalIgnoreCase) ||
                            machineVar.Equals("machineProto", StringComparison.OrdinalIgnoreCase))
                        {
                            targetMachineId = localMachines[0].Id;
                        }
                        else
                        {
                            targetMachineId = ResolveFallbackMachineId(machineVar, localMachines);
                        }
                    }
                    else
                    {
                        targetMachineId = machineVar switch
                        {
                            "wellPumpProto" => "WellPump",
                            "wellPumpProto2" => "WellPumpT2",
                            _ => machineVar
                        };
                    }

                    // Cas particulier pour CarbonDioxideInjection -> GasInjectionPump
                    // WellPumpsData.cs : Recipe CarbonDioxideInjection était liée à OilPump au lieu de GasInjectionPump
                    if (recipeId.Equals("CarbonDioxideInjection", StringComparison.OrdinalIgnoreCase))
                    {
                        targetMachineId = "GasInjectionPump";
                    }



                    recipe.MachineBindings.Add(new MachineBinding
                    {
                        MachineId = targetMachineId,
                        DurationSeconde = duration,
                        OutputMultiplier = multiplier
                    });
                }


                data.Recipes.Add(recipe);
            }


            // 1.0.90
            // =========================================================================
            // Support spécifique pour les générateurs diesel (DieselGeneratorsData.cs)
            // =========================================================================
            var dieselGenMatches = Regex.Matches(code,
                @"new\s+ElectricityGeneratorFromProductProto\s*\(\s*(\w+),\s*[^,]+,\s*[^,]+,\s*[^,]+,\s*(\d+)\.Kw\(\),\s*[^,]+,\s*\w+\.WithQuantity\((\d+)\),\s*[^,]+?\.(\w+)\)\.WithQuantity\((\d+)\),\s*[^,]+,\s*(\d+),\s*(\d+)\.Seconds\(\)",
                RegexOptions.Singleline);

            foreach (Match m in dieselGenMatches)
            {
                string rawId = m.Groups[1].Value;
                string machineId = idVarMap.TryGetValue(rawId, out var mappedId) ? mappedId : rawId;
                int powerKw = int.Parse(m.Groups[2].Value);
                int dieselQty = int.Parse(m.Groups[3].Value);
                string byproductId = m.Groups[4].Value;
                int byproductQty = int.Parse(m.Groups[5].Value);
                string duration = m.Groups[7].Value;

                string recipeId = $"{machineId}_Generation";
                if (data.Recipes.Any(r => r.RecipeId == recipeId)) continue;

                var genRecipe = new RecipeModel
                {
                    RecipeId = recipeId,
                    SourceFile = sourceFileName
                };

                // Entrée : Diesel
                genRecipe.Inputs.Add(CreateRecipeItem(dieselQty, "Diesel", productsCatalog));

                // Sortie 1 : Électricité (en kW)
                genRecipe.Outputs.Add(CreateRecipeItem(powerKw, "Electricity", productsCatalog));

                // Sortie 2 : Rejet (PollutedAir ou Exhaust)
                genRecipe.Outputs.Add(CreateRecipeItem(byproductQty, byproductId, productsCatalog));

                genRecipe.MachineBindings.Add(new MachineBinding
                {
                    MachineId = machineId,
                    DurationSeconde = duration,
                    OutputMultiplier = 1
                });

                data.Recipes.Add(genRecipe);
            }



            // 1.1.6
            // =========================================================================
            // Support spécifique pour DataCenter (1 Recette unique avec Levels 0 à 48)
            // =========================================================================
            if (code.Contains("DataCenterProtoBuilder") || code.Contains("ServerRackProto"))
            {
                // 1. Enregistrement de la machine DataCenter dans data.Machines
                if (!data.Machines.Any(m => m.Id == "DataCenter"))
                {
                    var dcMachine = new MachineModel
                    {
                        VariableName = "DataCenter",
                        Id = "DataCenter",
                        Name = "Data center",
                        Description = "A data center is used to host server racks that you add to it. It is highly scalable and makes computing more affordable. Each added server rack provides computing. It is worth noting that each server rack has its power, cooling, and maintenance demands.",
                        SourceFile = sourceFileName,
                        IconOrPrefab = "Assets/Base/Buildings/DataCenter/DataCenter.prefab",
                        ElectricityConsumptionKW = 0 // Dépend du nombre de baies installées (85 kW / baie)
                    };

                    // Extraction du coût de construction, ouvriers et maintenance de base (Costs.Buildings.Datacenter)
                    if (costsCatalog.TryGetValue("Datacenter", out var dcCost) || costsCatalog.TryGetValue("DataCenter", out dcCost))
                    {
                        dcMachine.Workers = dcCost.Workers;
                        // Maintenance de base du bâtiment seul (4x MaintenanceT3)
                        dcMachine.Maintenance = dcCost.Maintenance
                            .Select(m => new CostItem { Quantity = m.Quantity, ProductId = m.ProductId })
                            .ToList();
                        dcMachine.ConstructionCost = dcCost.Materials
                            .Select(mat => new CostItem { Quantity = mat.Quantity, ProductId = mat.ProductId })
                            .ToList();
                    }

                    // Ajout direct à data.Machines ET localMachines / machineVarMap
                    data.Machines.Add(dcMachine);
                    localMachines.Add(dcMachine);
                    machineVarMap["DataCenter"] = dcMachine;
                }


                // 2. Création de la recette unique "DataCenter_RackComputation"
                //    - La racine (Inputs / Outputs) et Levels[0] contiennent toutes les ressources avec Quantity = 0
                //      (sauf MaintenanceT3 qui vaut 4.0 à vide, soit la maintenance fixe du bâtiment)
                //    - Levels[1..48] contiennent les valeurs pré-calculées en dur pour chaque nombre de racks
                string recipeId = "DataCenter_RackComputation";
                if (!data.Recipes.Any(r => r.RecipeId == recipeId))
                {
                    const int maxRacks = 48;

                    var dcRecipe = new RecipeModel
                    {
                        RecipeId = recipeId,
                        SourceFile = sourceFileName,
                        MaxLevel = maxRacks,
                        Levels = new List<RecipeLevel>()
                    };

                    // Racine de la recette = Level 0 (0 rack : ressources listées avec quantité 0 + maintenance fixe 4.0)
                    dcRecipe.Inputs.Add(CreateRecipeItem(0.0, "ChilledWater", productsCatalog));
                    dcRecipe.Inputs.Add(CreateRecipeItem(0.0, "Electricity", productsCatalog));
                    dcRecipe.Inputs.Add(CreateRecipeItem(4.0, "MaintenanceT3", productsCatalog));

                    dcRecipe.Outputs.Add(CreateRecipeItem(0.0, "Computing", productsCatalog));
                    dcRecipe.Outputs.Add(CreateRecipeItem(0.0, "Water", productsCatalog));

                    // Génération en dur de tous les paliers de 0 à 48 racks
                    for (int racks = 0; racks <= maxRacks; racks++)
                    {
                        // Calcul des quantités pour ce palier (pour racks == 0, tout vaut 0 sauf maintenance fixe = 4.0)
                        double waterQty = Math.Round(racks * 0.5, 2);
                        int electricityKw = racks * 85;
                        double maintenanceT3Qty = Math.Round(4.0 + (racks * 0.8), 2);
                        int computingQty = racks * 4;

                        var levelEntry = new RecipeLevel
                        {
                            Level = racks
                        };

                        // Entrées (toujours dans le même ordre, y compris au Level 0 avec Quantity = 0)
                        levelEntry.Inputs.Add(CreateRecipeItem(waterQty, "ChilledWater", productsCatalog));
                        levelEntry.Inputs.Add(CreateRecipeItem(electricityKw, "Electricity", productsCatalog));
                        levelEntry.Inputs.Add(CreateRecipeItem(maintenanceT3Qty, "MaintenanceT3", productsCatalog));

                        // Sorties (toujours dans le même ordre, y compris au Level 0 avec Quantity = 0)
                        levelEntry.Outputs.Add(CreateRecipeItem(computingQty, "Computing", productsCatalog));
                        levelEntry.Outputs.Add(CreateRecipeItem(waterQty, "Water", productsCatalog));

                        dcRecipe.Levels.Add(levelEntry);
                    }

                    // Liaison au bâtiment DataCenter (cycle de 60 secondes)
                    dcRecipe.MachineBindings.Add(new MachineBinding
                    {
                        MachineId = "DataCenter",
                        DurationSeconde = "60",
                        OutputMultiplier = 1
                    });

                    data.Recipes.Add(dcRecipe);
                }

            }


            // 1.1.6
            // =========================================================================
            // Support spécifique pour les réacteurs nucléaires (NuclearReactorsData.cs)
            // 1 Recette par mode/combustible avec Levels 0 à MaxPowerLevel en dur
            // =========================================================================
            if (code.Contains("NuclearReactorProto"))
            {
                // 1. Déclaration des 3 bâtiments nucléaires dans data.Machines
                var nuclearDefs = new[]
                {
                    new
                    {
                        Id = "NuclearReactor",
                        CostKey = "NuclearReactor",
                        Name = "Nuclear reactor",
                        Desc = "Thermal reactor that maintains nuclear chain reaction from enriched uranium rods. The reaction releases a large amount of energy utilized for steam generation. This plant can be set up to effectively provide up to 90 MW of electricity when running on full power. Beware that spent fuel is radioactive and can harm the population if not stored in a specialized facility.",
                        Prefab = "Assets/Base/Buildings/NuclearReactors/NuclearReactorT1.prefab",
                        NextTier = (string?)"NuclearReactorT2"
                    },
                    new
                    {
                        Id = "NuclearReactorT2",
                        CostKey = "NuclearReactorT2",
                        Name = "Nuclear reactor II",
                        Desc = "Advanced thermal reactor that provides increased throughput. This reactor is also able to utilize MOX fuel. It can also regulate its power level automatically (if computing is provided). This plant can be set up to effectively provide up to 120 MW of electricity when running on full power.",
                        Prefab = "Assets/Base/Buildings/NuclearReactors/NuclearReactorT2.prefab",
                        NextTier = (string?)"FastBreederReactor"
                    },
                    new
                    {
                        Id = "FastBreederReactor",
                        CostKey = "NuclearReactorT3", // Dans Costs.cs, le FBR utilise la clé NuclearReactorT3
                        Name = "Fast breeder reactor",
                        Desc = "Fast breeder reactor is a nuclear reactor in which the fission chain reaction is sustained by fast neutrons. This process needs highly enriched fuel and produces large amounts of heat. The core containing enriched fuel is surrounded by a blanket of fissionable material which is bombarded by the fast neutrons and transformed into fissile fuel. It runs under higher operating temperatures to produce super pressurized steam (800 °C). This plant can be set up to effectively provide up to 240 MW of electricity when running on full power.",
                        Prefab = "Assets/Base/Buildings/NuclearReactors/FastReactor.prefab",
                        NextTier = (string?)null
                    }
                };

                foreach (var nd in nuclearDefs)
                {
                    if (!data.Machines.Any(m => m.Id == nd.Id))
                    {
                        var reactorMachine = new MachineModel
                        {
                            VariableName = nd.Id,
                            Id = nd.Id,
                            Name = nd.Name,
                            Description = nd.Desc,
                            SourceFile = sourceFileName,
                            IconOrPrefab = nd.Prefab,
                            ElectricityConsumptionKW = 0,
                            NextTierId = nd.NextTier
                        };

                        // Extraction des coûts de construction, ouvriers et maintenance depuis Costs.Buildings
                        if (costsCatalog.TryGetValue(nd.CostKey, out var nCost))
                        {
                            reactorMachine.Workers = nCost.Workers;
                            reactorMachine.Maintenance = nCost.Maintenance
                                .Select(m => new CostItem { Quantity = m.Quantity, ProductId = m.ProductId })
                                .ToList();
                            reactorMachine.ConstructionCost = nCost.Materials
                                .Select(mat => new CostItem { Quantity = mat.Quantity, ProductId = mat.ProductId })
                                .ToList();
                        }

                        data.Machines.Add(reactorMachine);
                        localMachines.Add(reactorMachine);
                        machineVarMap[nd.Id] = reactorMachine;
                    }
                }



                // 2. Helper local pour créer UNE recette unique contenant tous les paliers (0 à maxLevel) en dur
                //    - Racine de la recette (Inputs / Outputs) = toutes les ressources listées avec Quantity = 0
                //    - Levels[0] = toutes les ressources listées avec Quantity = 0 (réacteur à l'arrêt)
                //    - Levels[1..maxLevel] = quantités unitaires multipliées par le niveau L
                void AddLeveledNuclearRecipe(
                    string recipeId,
                    string machineId,
                    string durationSec,
                    int maxLevel,
                    (double qty, string prod)[] unitInputs,
                    (double qty, string prod)[] unitOutputs)
                {
                    if (data.Recipes.Any(r => r.RecipeId == recipeId)) return;

                    var rModel = new RecipeModel
                    {
                        RecipeId = recipeId,
                        SourceFile = sourceFileName,
                        MaxLevel = maxLevel,
                        Levels = new List<RecipeLevel>()
                    };

                    // Remplissage de la racine de la recette avec Quantity = 0 (correspond au Level 0 / arrêt)
                    foreach (var inp in unitInputs)
                    {
                        rModel.Inputs.Add(CreateRecipeItem(0.0, inp.prod, productsCatalog));
                    }
                    foreach (var outp in unitOutputs)
                    {
                        rModel.Outputs.Add(CreateRecipeItem(0.0, outp.prod, productsCatalog));
                    }

                    // Génération en dur de chaque palier de 0 à maxLevel
                    // Pour lvl == 0 : inp.qty * 0 = 0.0 et outp.qty * 0 = 0.0 (les noms des ressources sont conservés)
                    // Pour lvl >= 1 : quantités exactes du palier L
                    for (int lvl = 0; lvl <= maxLevel; lvl++)
                    {
                        var levelEntry = new RecipeLevel
                        {
                            Level = lvl
                        };

                        foreach (var inp in unitInputs)
                        {
                            levelEntry.Inputs.Add(CreateRecipeItem(inp.qty * lvl, inp.prod, productsCatalog));
                        }

                        foreach (var outp in unitOutputs)
                        {
                            levelEntry.Outputs.Add(CreateRecipeItem(outp.qty * lvl, outp.prod, productsCatalog));
                        }

                        rModel.Levels.Add(levelEntry);
                    }

                    rModel.MachineBindings.Add(new MachineBinding
                    {
                        MachineId = machineId,
                        DurationSeconde = durationSec,
                        OutputMultiplier = 1
                    });

                    data.Recipes.Add(rModel);
                }

                // 3. Réacteur Nucléaire T1 (MaxLevel = 3, cycle de 120s)
                AddLeveledNuclearRecipe(
                    "NuclearReactor_Uranium", "NuclearReactor", "120", maxLevel: 3,
                    new[] { (1.0, "UraniumRod"), (192.0, "Water") },
                    new[] { (1.0, "SpentFuel"), (192.0, "SteamHi") });

                // 4. Réacteur Nucléaire T2 (MaxLevel = 4, cycle de 120s : UraniumRod et MoxRod)
                AddLeveledNuclearRecipe(
                    "NuclearReactorT2_Uranium", "NuclearReactorT2", "120", maxLevel: 4,
                    new[] { (1.0, "UraniumRod"), (192.0, "Water") },
                    new[] { (1.0, "SpentFuel"), (192.0, "SteamHi") });

                AddLeveledNuclearRecipe(
                    "NuclearReactorT2_Mox", "NuclearReactorT2", "120", maxLevel: 4,
                    new[] { (1.0, "MoxRod"), (192.0, "Water") },
                    new[] { (1.0, "SpentMox"), (192.0, "SteamHi") });


                // 5. Fast Breeder Reactor (FBR, MaxLevel = 4, base 60s, 3 étapes d'enrichissement)

                // Étape 0 : Fission pure (FuelMultiplier = 50%, BreedingRatio = 0, SteamReductionDiv = 1)
                // Grâce au multiplicateur de combustible à 50%, le réacteur consomme 2x moins de CoreFuel
                // (2.0 par 60s au lieu de 4.0) pour la même production de vapeur (96 SteamSp).
                AddLeveledNuclearRecipe(
                    "FastBreederReactor_CoreOnly", "FastBreederReactor", "60", maxLevel: 4,
                    new[] { (2.0, "CoreFuel"), (96.0, "Water") },
                    new[] { (2.0, "CoreFuelDirty"), (96.0, "SteamSp") });

                // Étape 1 : Surgénération 1x par défaut (FuelMultiplier = 100%, BreedingRatio = 1, SteamReductionDiv = 1)
                AddLeveledNuclearRecipe(
                    "FastBreederReactor_Breeding1x", "FastBreederReactor", "60", maxLevel: 4,
                    new[] { (4.0, "CoreFuel"), (4.0, "BlanketFuel"), (96.0, "Water") },
                    new[] { (4.0, "CoreFuelDirty"), (4.0, "BlanketFuelEnriched"), (96.0, "SteamSp") });

                // Étape 2 : Surgénération 3x (FuelMultiplier = 100%, BreedingRatio = 3, SteamReductionDiv = 4)
                // La production de vapeur est divisée par 4 (24 SteamSp au lieu de 96) au profit de l'enrichissement.
                AddLeveledNuclearRecipe(
                    "FastBreederReactor_Breeding3x", "FastBreederReactor", "60", maxLevel: 4,
                    new[] { (4.0, "CoreFuel"), (12.0, "BlanketFuel"), (24.0, "Water") },
                    new[] { (4.0, "CoreFuelDirty"), (12.0, "BlanketFuelEnriched"), (24.0, "SteamSp") });

            }





            // 1.0.84
            // =========================================================================
            // 6. Support spécifique pour MicrochipMakerData.cs (recettes en boucle)
            // =========================================================================
            if (code.Contains("createMicrochipRecipes"))
            {
                string[] stages = new[]
                {
                    "MicrochipsStage1A", "MicrochipsStage1B", "MicrochipsStage1C",
                    "MicrochipsStage2A", "MicrochipsStage2B", "MicrochipsStage2C",
                    "MicrochipsStage3A", "MicrochipsStage3B", "MicrochipsStage3C",
                    "MicrochipsStage4A", "MicrochipsStage4B"
                };

                // On génère les recettes pour MicrochipMachine (T1: 30s, mult=1) et MicrochipMachineT2 (T2: 20s, mult=2)
                var microchipConfigs = new[]
                {
                    (MachineId: "MicrochipMachine", Duration: "30", Mult: 1),
                    (MachineId: "MicrochipMachineT2", Duration: "20", Mult: 2)
                };

                foreach (var cfg in microchipConfigs)
                {
                    string prevProd = "SiliconWafer";
                    int num = 0;

                    for (int i = 0; i < stages.Length; i++)
                    {
                        string nextProd = stages[i];
                        string recipeId = $"{cfg.MachineId}_{nextProd}";

                        var recipe = new RecipeModel
                        {
                            RecipeId = recipeId,
                            SourceFile = sourceFileName
                        };

                        // Entrée principale (Wafer ou étape précédente)
                        recipe.Inputs.Add(CreateRecipeItem(3 * cfg.Mult, prevProd, productsCatalog));

                        // Entrées secondaires selon l'étape (i % 3)
                        switch (i % 3)
                        {
                            case 0:
                                recipe.Inputs.Add(CreateRecipeItem(cfg.Mult, "Acid", productsCatalog));
                                recipe.Inputs.Add(CreateRecipeItem(cfg.Mult, "Water", productsCatalog));
                                break;
                            case 1:
                                recipe.Inputs.Add(CreateRecipeItem(cfg.Mult, "Copper", productsCatalog));
                                recipe.Inputs.Add(CreateRecipeItem(cfg.Mult, "Plastic", productsCatalog));
                                break;
                            case 2:
                                int goldQty = (num != 2) ? 1 : cfg.Mult;
                                recipe.Inputs.Add(CreateRecipeItem(goldQty, "Gold", productsCatalog));
                                num++;
                                break;
                        }

                        // Sortie de l'étape
                        recipe.Outputs.Add(CreateRecipeItem(3 * cfg.Mult, nextProd, productsCatalog));

                        recipe.MachineBindings.Add(new MachineBinding
                        {
                            MachineId = cfg.MachineId,
                            DurationSeconde = cfg.Duration,
                            OutputMultiplier = 1
                        });

                        data.Recipes.Add(recipe);
                        prevProd = nextProd;
                    }

                    // Étape finale -> Microchips
                    var finalRecipe = new RecipeModel
                    {
                        RecipeId = $"{cfg.MachineId}_MicrochipProdFinalStage",
                        SourceFile = sourceFileName
                    };
                    finalRecipe.Inputs.Add(CreateRecipeItem(3 * cfg.Mult, prevProd, productsCatalog));
                    finalRecipe.Inputs.Add(CreateRecipeItem(cfg.Mult, "Gold", productsCatalog));
                    finalRecipe.Outputs.Add(CreateRecipeItem(6 * cfg.Mult, "Microchips", productsCatalog));

                    finalRecipe.MachineBindings.Add(new MachineBinding
                    {
                        MachineId = cfg.MachineId,
                        DurationSeconde = cfg.Duration,
                        OutputMultiplier = 1
                    });

                    data.Recipes.Add(finalRecipe);
                }

            }


            // 1.1.2
            // =========================================================================
            // Support spécifique pour ShredderData.cs (Recettes de décompactage)
            // =========================================================================
            if (code.Contains("generateUnpressingRecipes") || sourceFileName.Equals("ShredderData.cs", StringComparison.OrdinalIgnoreCase))
            {
                // Configuration des 6 recettes de décompactage standard du jeu (1 bloc pressé -> 3 loose ou 6 loose)
                var unpressingConfigs = new[]
                {
                    (RecipeId: "ShreddingIronScrap",     InputQty: 4.0, InputProd: "IronScrapPressed",     OutputQty: 12.0, OutputProd: "IronScrap"),
                    (RecipeId: "ShreddingAluminumScrap", InputQty: 4.0, InputProd: "AluminumScrapPressed", OutputQty: 12.0, OutputProd: "AluminumScrap"),
                    (RecipeId: "ShreddingCopperScrap",   InputQty: 4.0, InputProd: "CopperScrapPressed",   OutputQty: 12.0, OutputProd: "CopperScrap"),
                    (RecipeId: "ShreddingGoldScrap",     InputQty: 4.0, InputProd: "GoldScrapPressed",     OutputQty: 12.0, OutputProd: "GoldScrap"),
                    (RecipeId: "ShreddingWaste",         InputQty: 4.0, InputProd: "WastePressed",         OutputQty: 12.0, OutputProd: "Waste"),
                    // 1.1.3 : Décompactage du verre brisé
                    (RecipeId: "ShreddingBrokenGlass",   InputQty: 4.0, InputProd: "BrokenGlassPressed",   OutputQty: 12.0, OutputProd: "BrokenGlass")
                };

                foreach (var cfg in unpressingConfigs)
                {
                    if (!data.Recipes.Any(r => r.RecipeId == cfg.RecipeId))
                    {
                        var shredRecipe = new RecipeModel
                        {
                            RecipeId = cfg.RecipeId,
                            SourceFile = sourceFileName
                        };

                        shredRecipe.Inputs.Add(CreateRecipeItem(cfg.InputQty, cfg.InputProd, productsCatalog));
                        shredRecipe.Outputs.Add(CreateRecipeItem(cfg.OutputQty, cfg.OutputProd, productsCatalog));

                        shredRecipe.MachineBindings.Add(new MachineBinding
                        {
                            MachineId = "Shredder",
                            DurationSeconde = "10",
                            OutputMultiplier = 1
                        });

                        data.Recipes.Add(shredRecipe);
                    }
                }
            }



            // 1.1.2
            // =========================================================================
            // Support spécifique pour CompactorData.cs (Recettes de compactage)
            // =========================================================================
            // CompactorData génère ses recettes à l'exécution via la fonction locale generatePressingRecipes.
            // On déclare ici explicitement les 6 recettes officielles du compacteur (ratio 6 loose -> 2 pressed)
            // afin de les intégrer proprement au catalogue Recipes.
            if (code.Contains("generatePressingRecipes") || sourceFileName.Equals("CompactorData.cs", StringComparison.OrdinalIgnoreCase))
            {
                var pressingConfigs = new[]
                {
                    (RecipeId: "PressingOfRecyclables",   InputQty: 6.0, InputProd: "Recyclables",    OutputQty: 2.0, OutputProd: "RecyclablesPressed"),
                    (RecipeId: "PressingOfCopperScrap",   InputQty: 6.0, InputProd: "CopperScrap",    OutputQty: 2.0, OutputProd: "CopperScrapPressed"),
                    (RecipeId: "PressingOfIronScrap",     InputQty: 6.0, InputProd: "IronScrap",      OutputQty: 2.0, OutputProd: "IronScrapPressed"),
                    (RecipeId: "PressingOfAluminumScrap", InputQty: 6.0, InputProd: "AluminumScrap",  OutputQty: 2.0, OutputProd: "AluminumScrapPressed"),
                    (RecipeId: "PressingOfGoldScrap",     InputQty: 6.0, InputProd: "GoldScrap",      OutputQty: 2.0, OutputProd: "GoldScrapPressed"),
                    (RecipeId: "PressingOfWaste",         InputQty: 6.0, InputProd: "Waste",          OutputQty: 2.0, OutputProd: "WastePressed")
                };

                foreach (var cfg in pressingConfigs)
                {
                    // Évite l'ajout en doublon si la recette est déjà référencée
                    if (!data.Recipes.Any(r => r.RecipeId == cfg.RecipeId))
                    {
                        var compactorRecipe = new RecipeModel
                        {
                            RecipeId = cfg.RecipeId,
                            SourceFile = sourceFileName
                        };

                        // Matière première en vrac (Loose)
                        compactorRecipe.Inputs.Add(CreateRecipeItem(cfg.InputQty, cfg.InputProd, productsCatalog));

                        // Produit compacté en bloc (Flat)
                        compactorRecipe.Outputs.Add(CreateRecipeItem(cfg.OutputQty, cfg.OutputProd, productsCatalog));

                        // Liaison à la machine Compactor (durée : 5 secondes)
                        compactorRecipe.MachineBindings.Add(new MachineBinding
                        {
                            MachineId = "Compactor",
                            DurationSeconde = "5",
                            OutputMultiplier = 1
                        });

                        data.Recipes.Add(compactorRecipe);
                    }
                }
            }



            // 1.1.0
            // =========================================================================
            // SUPPORT SPÉCIFIQUE : Turbines à vapeur (TurbinesData.cs)
            // =========================================================================
            //new MechPowerGeneratorFromProductProto(
            //  id,                               // ID de la turbine
            //  strings,                          // Nom / Description
            //  layout,                           // Layout 3D / Ports
            //  costs,                            // Coût de construction
            //  RECIPE_DURATION,                  // Durée : 10 secondes (défini dans static TurbinesData())
            //  8.Of(SteamSp),                    // INPUT : Produit d'entrée et quantité (ex: 8 SteamSp)
            //  8.Of(SteamHi),                    // OUTPUT 1 : Vapeur détendue renvoyée (ex: 8 SteamHi)
            //  orThrow,                          // OUTPUT 2 : MechanicalPower
            //  MechPower.FromKw(18000),          // QUANTITÉ de puissance mécanique générée (18 000 kW)
            //  ...
            //  );


            if (code.Contains("MechPowerGeneratorFromProductProto"))
            {
                // Étape 1 : Dictionnaire pour associer les variables d'identifiant (ex: id -> TurbineSuperPress, id2 -> TurbineHighPressT2)
                var turbineIdMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                // Détecte les assignations directes : StaticEntityProto.ID id = Ids.Machines.TurbineSuperPress;
                var assignMatches = Regex.Matches(code, @"(?:StaticEntityProto\.ID\s+)?(\w+)\s*=\s*Ids\.Machines\.(\w+);");
                foreach (Match m in assignMatches)
                {
                    turbineIdMap[m.Groups[1].Value.Trim()] = m.Groups[2].Value.Trim();
                }

                // Étape 2 : Découpage par instanciation de MechPowerGeneratorFromProductProto
                // On isole chaque instanciation pour ne pas mélanger les paramètres d'une turbine avec la suivante
                var constructorInstances = Regex.Matches(code, @"new\s+MechPowerGeneratorFromProductProto\s*\(([\s\S]*?)\.prefab""", RegexOptions.Multiline);

                foreach (Match inst in constructorInstances)
                {
                    string block = inst.Groups[1].Value;

                    // 1. Extraction de la machine cible (soit une variable locale comme 'id', soit 'Ids.Machines.TurbineSuperPress')
                    var idMatch = Regex.Match(block, @"^\s*(?:Ids\.Machines\.)?(\w+)");
                    if (!idMatch.Success) continue;

                    string rawId = idMatch.Groups[1].Value.Trim();
                    string machineId = turbineIdMap.TryGetValue(rawId, out var resolvedId) ? resolvedId : rawId;

                    // 2. Extraction du produit d'entrée (Vapeur consommée, ex: 8.Of(...Ids.Products.SteamSp))
                    // On cherche spécifiquement la séquence : Chiffre.Of(...Ids.Products.NomProduit...)
                    var inMatch = Regex.Match(block, @"(\d+)\.Of\([\s\S]*?Ids\.Products\.(\w+)");
                    if (!inMatch.Success) continue;

                    int inQty = int.Parse(inMatch.Groups[1].Value);
                    string inSteamType = inMatch.Groups[2].Value;

                    // 3. Extraction du produit de sortie (Vapeur rejetée, ex: 8.Of(...Ids.Products.SteamHi))
                    // On cherche la deuxième occurrence de .Of( après la première
                    string afterFirstOf = block.Substring(inMatch.Index + inMatch.Length);
                    var outMatch = Regex.Match(afterFirstOf, @"(\d+)\.Of\([\s\S]*?Ids\.Products\.(\w+)");
                    if (!outMatch.Success) continue;

                    int outQty = int.Parse(outMatch.Groups[1].Value);
                    string outSteamType = outMatch.Groups[2].Value;

                    // 4. Extraction de la puissance mécanique en kW (ex: MechPower.FromKw(18000))
                    var powerMatch = Regex.Match(block, @"MechPower\.FromKw\((\d+)\)");
                    if (!powerMatch.Success) continue;

                    int rawPowerKw = int.Parse(powerMatch.Groups[1].Value);

                    // =====================================================================
                    // CORRECTION : Division par 6
                    // La valeur dans le code est pour 60s, mais le cycle dure 10s (60 / 10 = 6).
                    // On divise par 6 pour obtenir la production affichée en jeu par cycle de 10s :
                    // - TurbineSuperPress : 18000 / 6 = 3000
                    // - TurbineHighPressT2 : 12000 / 6 = 2000
                    // - TurbineHighPress : 6000 / 6 = 1000
                    // - TurbineLowPressT2 : 6000 / 6 = 1000
                    // - TurbineLowPress : 3000 / 6 = 500
                    // =====================================================================
                    double displayedPower = rawPowerKw / 6.0;


                    // 5. Création et enregistrement de la recette synthétique
                    string recipeId = $"{machineId}_Generation";
                    if (data.Recipes.Any(r => r.RecipeId == recipeId)) continue;

                    var turbineRecipe = new RecipeModel
                    {
                        RecipeId = recipeId,
                        SourceFile = sourceFileName
                    };

                    // Entrée : Vapeur consommée (ex: 8 SteamSp, 8 SteamHi, 4 SteamLo...)
                    turbineRecipe.Inputs.Add(CreateRecipeItem(inQty, inSteamType, productsCatalog));

                    // Sortie 1 : Vapeur refroidie rejetée (ex: 8 SteamHi, 8 SteamLo, 4 SteamDepleted...)
                    turbineRecipe.Outputs.Add(CreateRecipeItem(outQty, outSteamType, productsCatalog));

                    // Sortie 2 : Puissance mécanique générée (MechanicalPower)
                    turbineRecipe.Outputs.Add(CreateRecipeItem(displayedPower, "MechanicalPower", productsCatalog));

                    // Liaison machine : durée constante de 10 secondes (RECIPE_DURATION)
                    turbineRecipe.MachineBindings.Add(new MachineBinding
                    {
                        MachineId = machineId,
                        DurationSeconde = "10",
                        OutputMultiplier = 1
                    });

                    data.Recipes.Add(turbineRecipe);
                }
            }




            // =========================================================================
            // 7. Support spécifique pour BurnerData.cs (recettes de combustion)
            // =========================================================================
            var burnerCalls = root.DescendantNodes()
                                  .OfType<InvocationExpressionSyntax>()
                                  .Where(i => i.Expression.ToString().EndsWith("addBurningRecipe", StringComparison.OrdinalIgnoreCase));

            foreach (var call in burnerCalls)
            {
                var args = call.ArgumentList.Arguments.Select(a => a.ToString().Trim()).ToList();
                if (args.Count >= 5)
                {
                    // args[0] = Ids.Recipes.LandfillBurning
                    // args[1] = Ids.Products.Waste
                    // args[2] = 6
                    // args[3] = 20.Seconds()
                    // args[4] = 3 (pollution)
                    var rMatch = Regex.Match(args[0], @"(?:Ids\.Recipes\.)?(\w+)");
                    var pMatch = Regex.Match(args[1], @"(?:Ids\.Products\.)?(\w+)");
                    if (!rMatch.Success || !pMatch.Success) continue;

                    string rId = rMatch.Groups[1].Value;
                    string inProd = pMatch.Groups[1].Value;

                    double inQty = 1;
                    if (double.TryParse(args[2], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double q))
                        inQty = q;

                    string dur = args[3].Replace(".Seconds()", "").Replace("Seconds()", "").Replace("(", "").Replace(")", "").Trim();

                    double pollution = 0;
                    if (double.TryParse(args[4], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double pol))
                        pollution = pol;

                    if (data.Recipes.Any(r => r.RecipeId == rId)) continue;

                    var r = new RecipeModel
                    {
                        RecipeId = rId,
                        SourceFile = sourceFileName
                    };

                    r.Inputs.Add(CreateRecipeItem(inQty, inProd, productsCatalog));
                    r.Outputs.Add(CreateRecipeItem(pollution, "PollutedAir", productsCatalog));

                    r.MachineBindings.Add(new MachineBinding
                    {
                        MachineId = "SolidBurner",
                        DurationSeconde = dur,
                        OutputMultiplier = 1
                    });

                    data.Recipes.Add(r);
                }
            }


            // =========================================================================
            // 8. Support générique des recettes dans fonctions locales
            //    (AssemblyData.cs, AnaerobicDigesterData.cs, IncinerationPlantData.cs, etc.)
            // =========================================================================
            foreach (var localFunc in root.DescendantNodes().OfType<LocalFunctionStatementSyntax>())
            {
                var bodyStr = localFunc.Body != null ? localFunc.Body.ToString() : localFunc.ToString();
                
                // 1.1.2
                // On ignore :
                // - addBurningRecipe (BurnerData, déjà traité à part)
                // - generateUnpressingRecipes (ShredderData, boucle dynamique en jeu)
                // - generatePressingRecipes (CompactorData, boucle dynamique en jeu qui produit le faux ID "iD")
                if (bodyStr.Contains("RecipeProtoBuilder.Start") &&
                        !localFunc.Identifier.Text.Equals("addBurningRecipe", StringComparison.OrdinalIgnoreCase) &&
                        !localFunc.Identifier.Text.Equals("generateUnpressingRecipes", StringComparison.OrdinalIgnoreCase) &&
                        !localFunc.Identifier.Text.Equals("generatePressingRecipes", StringComparison.OrdinalIgnoreCase))
                    {
                    string funcName = localFunc.Identifier.Text;

                    // Récupère les noms des paramètres de la fonction locale dans l'ordre
                    // Ex AnaerobicDigester : [id, productIn, duration, quantityIn, gasOut, compostOut]
                    // Ex IncinerationPlant : [recipeId, fuelId, isPressedWaste]
                    var paramNames = localFunc.ParameterList.Parameters
                                              .Select(p => p.Identifier.Text)
                                              .ToList();

                    var invocations = root.DescendantNodes()
                                          .OfType<InvocationExpressionSyntax>()
                                          .Where(i => i.Expression.ToString() == funcName);

                    foreach (var invocation in invocations)
                    {
                        var argSyntaxes = invocation.ArgumentList.Arguments;

                        if (argSyntaxes.Count == 0) continue;

                        string resolvedBody = bodyStr;
                        var callNumVars = new Dictionary<string, double>(numVars);
                        var boolParams = new Dictionary<string, bool>();

                        // 1. Association de chaque paramètre à sa valeur passée lors de l'appel
                        for (int i = 0; i < argSyntaxes.Count; i++)
                        {
                            var argSyntax = argSyntaxes[i];

                            // Gère les arguments nommés (ex: "isPressedWaste: false") ou par position
                            string pName = argSyntax.NameColon != null
                                ? argSyntax.NameColon.Name.Identifier.Text
                                : (i < paramNames.Count ? paramNames[i] : string.Empty);

                            if (string.IsNullOrEmpty(pName)) continue;

                            // Prend uniquement l'expression (sans "isPressedWaste:")
                            string argVal = argSyntax.Expression.ToString().Trim();

                            if (bool.TryParse(argVal, out bool bVal))
                            {
                                boolParams[pName] = bVal;
                            }

                            string cleanNum = argVal.Replace(".Quantity()", "").Replace(".Seconds()", "").Trim();
                            if (double.TryParse(cleanNum, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double dVal))
                            {
                                callNumVars[pName] = dVal;
                            }

                            // Remplace le nom du paramètre dans le corps de la fonction par sa valeur réelle
                            resolvedBody = Regex.Replace(resolvedBody, $@"\b{Regex.Escape(pName)}\b", argVal);
                        }

                        // 2. Évaluation des opérateurs ternaires booléens (ex: "true ? 16 : 48" ou "false ? Ids.Products.WastePressed : Ids.Products.Waste")
                        resolvedBody = Regex.Replace(
                            resolvedBody,
                            @"\b(true|false)\s*\?\s*([^:,)]+?)\s*:\s*([^,)]+)",
                            m => bool.Parse(m.Groups[1].Value) ? m.Groups[2].Value.Trim() : m.Groups[3].Value.Trim()
                        );

                        // 3. Extraction de l'identifiant de la recette
                        string rId = string.Empty;
                        var rMatch = Regex.Match(resolvedBody, @"RecipeProtoBuilder\.Start\(\s*(?:Ids\.Recipes\.)?(\w+)\s*\)");
                        if (rMatch.Success)
                        {
                            rId = rMatch.Groups[1].Value;
                        }
                        if (string.IsNullOrEmpty(rId) || data.Recipes.Any(r => r.RecipeId == rId)) continue;

                        // 4. Recherche de la machine cible
                        string targetMachineId = localMachines.Count > 0 ? localMachines[0].Id : "AssemblyRoboticT2";

                        var bindMatch = Regex.Match(resolvedBody, @"BindTo\(\s*(\w+)");
                        if (bindMatch.Success)
                        {
                            string bMachVar = bindMatch.Groups[1].Value;
                            if (machineVarMap.TryGetValue(bMachVar, out var bm)) targetMachineId = bm.Id;
                            else if (data.Machines.Any(mac => mac.Id.Equals(bMachVar, StringComparison.OrdinalIgnoreCase)))
                                targetMachineId = data.Machines.First(mac => mac.Id.Equals(bMachVar, StringComparison.OrdinalIgnoreCase)).Id;
                        }

                        foreach (var argSyntax in argSyntaxes)
                        {
                            string argExpr = argSyntax.Expression.ToString().Trim();
                            if (machineVarMap.TryGetValue(argExpr, out var mach)) { targetMachineId = mach.Id; break; }
                            var machMatch = Regex.Match(argExpr, @"Ids\.Machines\.(\w+)");
                            if (machMatch.Success) { targetMachineId = machMatch.Groups[1].Value; break; }
                        }

                        if (rId.StartsWith("MoxRodsAssembly", StringComparison.OrdinalIgnoreCase))
                        {
                            targetMachineId = "AssemblyRoboticT1";
                        }

                        // 5. Recherche de la durée
                        string duration = "20";
                        var bDurMatch = Regex.Match(resolvedBody, @"BindTo\([^,]+,\s*([^,\)]+)");
                        
                        if (bDurMatch.Success)
                        {
                            //string dExpr = bDurMatch.Groups[1].Value
                            //    .Replace(".Seconds()", "")
                            //    .Replace("Seconds()", "")
                            //    .Replace("(", "")
                            //    .Replace(")", "")
                            //    .Trim();
                            string dExpr = Regex.Replace(bDurMatch.Groups[1].Value, @"\.?Seconds(?:\(\))?", "", RegexOptions.IgnoreCase)
                                                .Replace("(", "")
                                                .Replace(")", "")
                                                .Trim();

                            duration = EvaluateDurationExpression(dExpr, durationVars);
                        }

                        var recipe = new RecipeModel
                        {
                            RecipeId = rId,
                            SourceFile = sourceFileName
                        };



                        // 6. Extraction des Inputs et Outputs sur le corps résolu
                        //string cleanBodyForIo = resolvedBody.Replace(".Quantity()", "");
                        //ParseInputsOutputs(cleanBodyForIo, recipe, productsCatalog, callNumVars);

                        //recipe.MachineBindings.Add(new MachineBinding
                        //{
                        //    MachineId = targetMachineId,
                        //    DurationSeconde = duration,
                        //    OutputMultiplier = 1
                        //});

                        //data.Recipes.Add(recipe);


                        // 1.1.2
                        // 6. Extraction des Inputs et Outputs sur le corps résolu
                        string cleanBodyForIo = resolvedBody.Replace(".Quantity()", "");
                        ParseInputsOutputs(cleanBodyForIo, recipe, productsCatalog, callNumVars);

                        // -------------------------------------------------------------------------
                        // Correctif IncinerationPlant : réinsertion du combustible principal (déchets)
                        // Les ternaires ou arguments de déchets compressés/bruts sont parfois omis par Roslyn
                        // -------------------------------------------------------------------------
                        if (rId.StartsWith("IncinerationOfWaste", StringComparison.OrdinalIgnoreCase))
                        {
                            bool isPressed = rId.Contains("Pressed");
                            string wasteProd = isPressed ? "WastePressed" : "Waste";
                            double wasteQty = isPressed ? 16.0 : 48.0;

                            // Si le déchet n'est pas déjà dans les entrées, on l'insère en tête (input 0)
                            if (!recipe.Inputs.Any(i => i.ProductId == wasteProd))
                            {
                                recipe.Inputs.Insert(0, CreateRecipeItem(wasteQty, wasteProd, productsCatalog));
                            }
                        }

                        // -------------------------------------------------------------------------
                        // Correctif Shredder : gestion du flag .EnableRecyclablesOutput()
                        // Ces recettes n'appellent pas .AddOutput(...) mais une méthode interne du jeu
                        // -------------------------------------------------------------------------
                        if (cleanBodyForIo.Contains("EnableRecyclablesOutput") && recipe.Outputs.Count == 0)
                        {
                            // En jeu, ShreddingRetiredWaste et ShreddingPolyCells produisent 1x Recyclables
                            recipe.Outputs.Add(CreateRecipeItem(1.0, "Recyclables", productsCatalog));
                        }

                        recipe.MachineBindings.Add(new MachineBinding
                        {
                            MachineId = targetMachineId,
                            DurationSeconde = duration,
                            OutputMultiplier = 1
                        });

                        data.Recipes.Add(recipe);

                    }
                }
            }


        }


        private RecipeItem CreateRecipeItem(double qty, string prodId, Dictionary<string, ProductInfo> productsCatalog)
        {
            var item = new RecipeItem { Quantity = qty, ProductId = prodId };
            if (productsCatalog.TryGetValue(prodId, out var prodInfo))
            {
                item.ProductName = prodInfo.Name;
                item.TransportType = prodInfo.TransportType;
                item.Color = prodInfo.Color;
                item.IconPath = prodInfo.IconPath;
            }
            return item;
        }


        private string ResolveFallbackMachineId(string varName, List<MachineModel> localMachines)
        {
            if (localMachines.Count == 0) return varName;

            // Détection du tier par suffixe numérique (machineProto2 -> T2, etc.)
            var tierMatch = Regex.Match(varName, @"(\d+)$");
            if (tierMatch.Success && int.TryParse(tierMatch.Groups[1].Value, out int tierNum))
            {
                if (tierNum >= 1 && tierNum <= localMachines.Count)
                {
                    return localMachines[tierNum - 1].Id;
                }
            }

            return localMachines[0].Id;
        }


        private string EvaluateDurationExpression(string expr, Dictionary<string, string> durationVars)
        {
            expr = expr.Trim();

            // Cas d'une multiplication : ex "2 * OilDistillationData.DURATION"
            var mulMatch = Regex.Match(expr, @"^(\d+)\s*\*\s*(.+)$");
            if (mulMatch.Success)
            {
                int factor = int.Parse(mulMatch.Groups[1].Value);
                string rightPart = mulMatch.Groups[2].Value.Trim();
                string resolvedRight = ResolveDurationToken(rightPart, durationVars);

                if (double.TryParse(resolvedRight, out double val))
                {
                    return (factor * val).ToString();
                }
                return $"{factor * 20}"; // Repli par défaut si DURATION est supposé à 20s
            }

            return ResolveDurationToken(expr, durationVars);
        }


        private string ResolveDurationToken(string token, Dictionary<string, string> durationVars)
        {
            token = token.Trim();

            // 1. Chiffre direct (ex: "20" ou "20s")
            if (double.TryParse(token.TrimEnd('s'), out _))
            {
                return token.TrimEnd('s');
            }

            // 2. Recherche prioritaire dans les variables locales du fichier (ex: duration = 3s, duration = 30s)
            if (durationVars.TryGetValue(token, out var resolved))
            {
                return resolved.TrimEnd('s');
            }

            // 3. Repli pour la constante de distillation du pétrole si non définie localement
            if (token.Contains("OilDistillationData") || token == "DURATION")
            {
                return "20";
            }

            return token;
        }


        // Détection tolérant les arguments optionnels (ports "D", "E" ou outputAtStart: true)
        // Méthode de parsing des inputs et outputs avec prise en compte des variables entières
        private void ParseInputsOutputs(string code, RecipeModel recipe, Dictionary<string, ProductInfo> productsCatalog, Dictionary<string, double> numVars)
        {
            // Regex acceptant soit des chiffres décimaux ([0-9\.]+), soit un nom de variable ([A-Za-z0-9_]+)
            var inMatches = Regex.Matches(code, @"AddInput\(\s*([A-Za-z0-9_\.]+)\s*,\s*Ids\.Products\.(\w+)(?:,[^)]*)?\)");

            foreach (Match m in inMatches)
            {
                string rawQty = m.Groups[1].Value;
                string prodId = m.Groups[2].Value;

                double qty = 1.0;
                if (double.TryParse(rawQty, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double directQty))
                {
                    qty = directQty;
                }
                else if (numVars.TryGetValue(rawQty, out double varQty))
                {
                    qty = varQty;
                }

                var item = new RecipeItem { Quantity = qty, ProductId = prodId };
                if (productsCatalog.TryGetValue(prodId, out var prodInfo))
                {
                    item.ProductName = prodInfo.Name;
                    item.TransportType = prodInfo.TransportType;
                    item.Color = prodInfo.Color;
                    item.IconPath = prodInfo.IconPath;
                }

                recipe.Inputs.Add(item);
            }

            var outMatches = Regex.Matches(code, @"AddOutput\(\s*([A-Za-z0-9_\.]+)\s*,\s*Ids\.Products\.(\w+)(?:,[^)]*)?\)");
            foreach (Match m in outMatches)
            {
                string rawQty = m.Groups[1].Value;
                string prodId = m.Groups[2].Value;

                double qty = 1.0;
                if (double.TryParse(rawQty, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double directQty))
                {
                    qty = directQty;
                }
                else if (numVars.TryGetValue(rawQty, out double varQty))
                {
                    qty = varQty;
                }

                var item = new RecipeItem { Quantity = qty, ProductId = prodId };
                if (productsCatalog.TryGetValue(prodId, out var prodInfo))
                {
                    item.ProductName = prodInfo.Name;
                    item.TransportType = prodInfo.TransportType;
                    item.Color = prodInfo.Color;
                    item.IconPath = prodInfo.IconPath;
                }

                recipe.Outputs.Add(item);
            }

        }


        // Ajout de la méthode de changement de langue :
        private void CmbLanguage_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (CmbLanguage.SelectedItem is System.Windows.Controls.ComboBoxItem item && item.Tag is string lang)
            {
                LocalizationManager.Instance.CurrentLanguage = lang;

                // Mise à jour du texte de statut si des données ont déjà été chargées
                if (_data.Products.Count > 0 || _data.Machines.Count > 0 || _data.Recipes.Count > 0)
                {
                    LblStatus.Text = LocalizationManager.Instance.GetStatusDone(_data.Products.Count, _data.Machines.Count, _data.Recipes.Count);
                    LblLogSummary.Text = LocalizationManager.Instance.GetLogSummary(_data.Products.Count, _data.Machines.Count, _data.Recipes.Count);
                }
            }
        }


    }

}