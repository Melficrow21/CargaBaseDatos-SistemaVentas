using System;
using System.IO;
using System.Data;
using System.Data.SqlClient;
using System.Collections.Generic;
using System.Linq;

namespace ProcesoETL_Ventas
{
    class Program
    {
        private static string connectionString = "Data Source=DESKTOP-9EAS1HR;Initial Catalog=SistemaAnalisisVentas;Integrated Security=True;";

        // Diccionarios en memoria: nombre -> ID
        private static Dictionary<string, int> categoriaIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, int> paisIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, int> ciudadIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // clave: "Ciudad|Pais"

        static void Main(string[] args)
        {
            Console.WriteLine("=========================================================");
            Console.WriteLine(" INICIANDO PROCESO ETL - C# & SQL SERVER (MODO SEGURO) ");
            Console.WriteLine(" Matricula: 2025-1136 | Estudiante: Melfis Valdez      ");
            Console.WriteLine("=========================================================\n");

            using (SqlConnection conn = new SqlConnection(connectionString))
            {
                try
                {
                    conn.Open();

                    Console.WriteLine(">>> Cargando catálogos (Categories, Countries, Cities)...\n");
                    CargarCatalogoCategorias(conn, "DataSources/products.csv");
                    CargarCatalogoPaisesCiudades(conn, "DataSources/customers.csv");
                    Console.WriteLine(">>> Catálogos listos.\n");

                    ProcesarArchivoCSV(conn, "DataSources/products.csv", "Products");
                    ProcesarArchivoCSV(conn, "DataSources/customers.csv", "Customers");
                    ProcesarArchivoCSV(conn, "DataSources/orders.csv", "Orders");
                    ProcesarArchivoCSV(conn, "DataSources/order_details.csv", "Order_Details");

                    Console.WriteLine("\n>>> ¡PROCESO ETL FINALIZADO CON ÉXITO EN LA BASE DE DATOS! <<<");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ERROR CRÍTICO] {ex.Message}");
                }
            }

            Console.WriteLine("\nPresiona cualquier tecla para salir...");
            Console.ReadKey();
        }

        // ================== CARGA DE CATÁLOGOS ==================

        private static void CargarCatalogoCategorias(SqlConnection conn, string rutaArchivo)
        {
            // 1. Cargar categorías existentes en la BD
            using (SqlCommand cmd = new SqlCommand("SELECT CategoryID, CategoryName FROM Categories", conn))
            using (SqlDataReader reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    categoriaIds[reader.GetString(1).Trim()] = reader.GetInt32(0);
                }
            }

            int siguienteId = categoriaIds.Count > 0 ? categoriaIds.Values.Max() + 1 : 1;

            // 2. Leer el CSV y detectar categorías nuevas
            if (!File.Exists(rutaArchivo)) return;

            using (StreamReader sr = new StreamReader(rutaArchivo))
            {
                sr.ReadLine(); // encabezado
                while (!sr.EndOfStream)
                {
                    string linea = sr.ReadLine();
                    if (string.IsNullOrWhiteSpace(linea)) continue;
                    string[] datos = linea.Split(',');
                    if (datos.Length < 3) continue;

                    string nombreCategoria = datos[2].Trim();
                    if (string.IsNullOrWhiteSpace(nombreCategoria)) continue;

                    if (!categoriaIds.ContainsKey(nombreCategoria))
                    {
                        using (SqlCommand insert = new SqlCommand(
                            "INSERT INTO Categories (CategoryID, CategoryName) VALUES (@id, @name)", conn))
                        {
                            insert.Parameters.AddWithValue("@id", siguienteId);
                            insert.Parameters.AddWithValue("@name", nombreCategoria);
                            insert.ExecuteNonQuery();
                        }
                        categoriaIds[nombreCategoria] = siguienteId;
                        Console.WriteLine($"   [Categories] Nueva categoría insertada: {nombreCategoria} (ID {siguienteId})");
                        siguienteId++;
                    }
                }
            }
        }

        private static void CargarCatalogoPaisesCiudades(SqlConnection conn, string rutaArchivo)
        {
            // 1. Cargar países existentes
            using (SqlCommand cmd = new SqlCommand("SELECT CountryID, CountryName FROM Countries", conn))
            using (SqlDataReader reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    paisIds[reader.GetString(1).Trim()] = reader.GetInt32(0);
                }
            }

            // 2. Cargar ciudades existentes (clave Ciudad|CountryID no la tenemos por nombre, así que reconstruimos por CityName + CountryID)
            using (SqlCommand cmd = new SqlCommand("SELECT CityID, CityName, CountryID FROM Cities", conn))
            using (SqlDataReader reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    string ciudad = reader.GetString(1).Trim();
                    int countryId = reader.GetInt32(2);
                    string paisNombre = paisIds.FirstOrDefault(p => p.Value == countryId).Key ?? "";
                    ciudadIds[$"{ciudad}|{paisNombre}"] = reader.GetInt32(0);
                }
            }

            int siguientePaisId = paisIds.Count > 0 ? paisIds.Values.Max() + 1 : 1;
            int siguienteCiudadId = ciudadIds.Count > 0 ? ciudadIds.Values.Max() + 1 : 1;

            if (!File.Exists(rutaArchivo)) return;

            using (StreamReader sr = new StreamReader(rutaArchivo))
            {
                sr.ReadLine(); // encabezado
                while (!sr.EndOfStream)
                {
                    string linea = sr.ReadLine();
                    if (string.IsNullOrWhiteSpace(linea)) continue;
                    string[] datos = linea.Split(',');
                    if (datos.Length < 7) continue;

                    string ciudad = datos[5].Trim();
                    string pais = datos[6].Trim();
                    if (string.IsNullOrWhiteSpace(ciudad) || string.IsNullOrWhiteSpace(pais)) continue;

                    // Insertar país si no existe
                    if (!paisIds.ContainsKey(pais))
                    {
                        using (SqlCommand insert = new SqlCommand(
                            "INSERT INTO Countries (CountryID, CountryName) VALUES (@id, @name)", conn))
                        {
                            insert.Parameters.AddWithValue("@id", siguientePaisId);
                            insert.Parameters.AddWithValue("@name", pais);
                            insert.ExecuteNonQuery();
                        }
                        paisIds[pais] = siguientePaisId;
                        siguientePaisId++;
                    }

                    // Insertar ciudad si no existe
                    string claveCiudad = $"{ciudad}|{pais}";
                    if (!ciudadIds.ContainsKey(claveCiudad))
                    {
                        int countryIdParaCiudad = paisIds[pais];
                        using (SqlCommand insert = new SqlCommand(
                            "INSERT INTO Cities (CityID, CityName, CountryID) VALUES (@id, @name, @countryId)", conn))
                        {
                            insert.Parameters.AddWithValue("@id", siguienteCiudadId);
                            insert.Parameters.AddWithValue("@name", ciudad);
                            insert.Parameters.AddWithValue("@countryId", countryIdParaCiudad);
                            insert.ExecuteNonQuery();
                        }
                        ciudadIds[claveCiudad] = siguienteCiudadId;
                        siguienteCiudadId++;
                    }
                }
            }

            Console.WriteLine($"   [Countries] Total países en catálogo: {paisIds.Count}");
            Console.WriteLine($"   [Cities] Total ciudades en catálogo: {ciudadIds.Count}");
        }

        // ================== PROCESAMIENTO GENERAL DE CSV ==================

        private static void ProcesarArchivoCSV(SqlConnection conn, string rutaArchivo, string nombreTabla)
        {
            Console.WriteLine($"Procesando origen: [{rutaArchivo}] -> Destino: [{nombreTabla}]");

            if (!File.Exists(rutaArchivo))
            {
                Console.WriteLine($"[ERROR] No se encontró el archivo en la ruta: {rutaArchivo}\n");
                return;
            }

            int procesados = 0;
            int insertados = 0;
            int rechazados = 0;
            HashSet<string> idsProcesados = new HashSet<string>();

            using (StreamReader sr = new StreamReader(rutaArchivo))
            {
                string encabezado = sr.ReadLine();

                while (!sr.EndOfStream)
                {
                    string linea = sr.ReadLine();
                    if (string.IsNullOrWhiteSpace(linea)) continue;

                    procesados++;
                    string[] datos = linea.Split(',');

                    try
                    {
                        if (datos.Length < 1 || string.IsNullOrWhiteSpace(datos[0]))
                        {
                            throw new Exception("Fila vacía o ID inicial inválido.");
                        }

                        string idClave = datos[0].Trim();

                        string llaveValidacion = idClave;
                        if (nombreTabla == "Order_Details")
                        {
                            llaveValidacion = datos.Length > 1 ? $"{datos[0].Trim()}-{datos[1].Trim()}" : idClave;
                        }

                        if (idsProcesados.Contains(llaveValidacion))
                        {
                            continue;
                        }
                        idsProcesados.Add(llaveValidacion);

                        EjecutarComandoSQL(conn, nombreTabla, datos);
                        insertados++;
                    }
                    catch (Exception ex)
                    {
                        rechazados++;
                        if (rechazados <= 3)
                        {
                            Console.WriteLine($"   [ERROR FILA {procesados}]: {ex.Message}");
                        }
                    }
                }
            }

            Console.WriteLine("--------------------------------========================");
            Console.WriteLine($" RESUMEN DE CARGA PARA: {nombreTabla}");
            Console.WriteLine($"  - Total Registros Procesados : {procesados}");
            Console.WriteLine($"  - Total Registros Insertados : {insertados}");
            Console.WriteLine($"  - Total Registros Rechazados : {rechazados}");
            Console.WriteLine("========================================================\n");
        }

        private static void EjecutarComandoSQL(SqlConnection conn, string tabla, string[] datos)
        {
            using (SqlCommand cmd = new SqlCommand())
            {
                cmd.Connection = conn;

                Func<string, int> ConvertirEntero = (val) => int.TryParse(val?.Replace("\"", "").Trim(), out int res) ? res : 0;
                Func<string, decimal> ConvertirDecimal = (val) => decimal.TryParse(val?.Replace("\"", "").Replace("$", "").Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal res) ? res : 0;
                Func<string, DateTime> ConvertirFecha = (val) => DateTime.TryParse(val?.Trim(), out DateTime res) ? res : DateTime.Now;

                switch (tabla)
                {
                    case "Products":
                        string nombreCategoria = datos.Length > 2 ? datos[2].Trim() : "";
                        if (!categoriaIds.TryGetValue(nombreCategoria, out int catId))
                        {
                            throw new Exception($"Categoría '{nombreCategoria}' no encontrada en catálogo.");
                        }

                        cmd.CommandText = "IF NOT EXISTS (SELECT 1 FROM Products WHERE ProductID = @id) " +
                                          "INSERT INTO Products (ProductID, ProductName, CategoryID, Price, Stock) " +
                                          "VALUES (@id, @name, @catId, @price, @stock)";
                        cmd.Parameters.AddWithValue("@id", ConvertirEntero(datos[0]));
                        cmd.Parameters.AddWithValue("@name", datos.Length > 1 ? datos[1].Trim() : "Producto Sin Nombre");
                        cmd.Parameters.AddWithValue("@catId", catId);
                        cmd.Parameters.AddWithValue("@price", datos.Length > 3 ? ConvertirDecimal(datos[3]) : 0);
                        cmd.Parameters.AddWithValue("@stock", datos.Length > 4 ? ConvertirEntero(datos[4]) : 0);
                        break;

                    case "Customers":
                        string ciudad = datos.Length > 5 ? datos[5].Trim() : "";
                        string pais = datos.Length > 6 ? datos[6].Trim() : "";
                        string claveCiudad = $"{ciudad}|{pais}";
                        if (!ciudadIds.TryGetValue(claveCiudad, out int cityId))
                        {
                            throw new Exception($"Ciudad '{ciudad}' ({pais}) no encontrada en catálogo.");
                        }

                        cmd.CommandText = "IF NOT EXISTS (SELECT 1 FROM Customers WHERE CustomerID = @p_CustomerID) " +
                                          "INSERT INTO Customers (CustomerID, FirstName, LastName, Email, Phone, CityID) " +
                                          "VALUES (@p_CustomerID, @p_FirstName, @p_LastName, @p_Email, @p_Phone, @p_CityID)";
                        cmd.Parameters.AddWithValue("@p_CustomerID", ConvertirEntero(datos[0]));
                        cmd.Parameters.AddWithValue("@p_FirstName", datos.Length > 1 ? datos[1].Trim() : "N/A");
                        cmd.Parameters.AddWithValue("@p_LastName", datos.Length > 2 ? datos[2].Trim() : "N/A");
                        cmd.Parameters.AddWithValue("@p_Email", datos.Length > 3 ? datos[3].Trim() : "sin_correo@correo.com");
                        cmd.Parameters.AddWithValue("@p_Phone", datos.Length > 4 ? datos[4].Trim() : "000-000-0000");
                        cmd.Parameters.AddWithValue("@p_CityID", cityId);
                        break;

                    case "Orders":
                        cmd.CommandText = "IF NOT EXISTS (SELECT 1 FROM Orders WHERE OrderID = @id) " +
                                          "IF EXISTS (SELECT 1 FROM Customers WHERE CustomerID = @custId) " +
                                          "INSERT INTO Orders (OrderID, CustomerID, OrderDate, Status) " +
                                          "VALUES (@id, @custId, @date, @status)";
                        cmd.Parameters.AddWithValue("@id", ConvertirEntero(datos[0]));
                        cmd.Parameters.AddWithValue("@custId", datos.Length > 1 ? ConvertirEntero(datos[1]) : 0);
                        cmd.Parameters.AddWithValue("@date", datos.Length > 2 ? ConvertirFecha(datos[2]) : DateTime.Now);
                        cmd.Parameters.AddWithValue("@status", datos.Length > 3 ? datos[3].Trim() : "Pendiente");
                        break;

                    case "Order_Details":
                        cmd.CommandText = "IF NOT EXISTS (SELECT 1 FROM Order_Details WHERE OrderID = @orderId AND ProductID = @prodId) " +
                                          "IF EXISTS (SELECT 1 FROM Orders WHERE OrderID = @orderId) " +
                                          "IF EXISTS (SELECT 1 FROM Products WHERE ProductID = @prodId) " +
                                          "INSERT INTO Order_Details (OrderID, ProductID, Quantity, TotalPrice) " +
                                          "VALUES (@orderId, @prodId, @qty, @total)";
                        cmd.Parameters.AddWithValue("@orderId", ConvertirEntero(datos[0]));
                        cmd.Parameters.AddWithValue("@prodId", datos.Length > 1 ? ConvertirEntero(datos[1]) : 0);
                        cmd.Parameters.AddWithValue("@qty", datos.Length > 2 ? ConvertirEntero(datos[2]) : 0);
                        cmd.Parameters.AddWithValue("@total", datos.Length > 3 ? ConvertirDecimal(datos[3]) : 0);
                        break;
                }

                if (!string.IsNullOrEmpty(cmd.CommandText))
                {
                    cmd.ExecuteNonQuery();
                }
            }
        }
    }
}