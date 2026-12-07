namespace AunorApi.Services;

// Marcas y modelos iniciales, tomados del inventario que se llevaba en Excel (con las marcas unificadas).
// Se siembran solo si la tabla está vacía; después se administran en Ajustes → Marcas y modelos.
public static class InventarioModelos
{
    // Una línea por marca: "Marca: modelo | modelo". Sin modelos queda solo la marca.
    const string Lista = """
        3Com: 3CFSU05
        Advantech: ARK-3500 | ARK-3520
        Avigilon: H5 SL WDR
        Axis: M1031-W | M1065-L | M3027 | M3037 | P1405-LE | P3225-LV Mk II | P5635-E | P5655-E | Q1614 | Q1615 Mk II | Q1615 Mk III
        Check Point: SBXN-100-1
        Cisco: 1921 | 2900 | AIR-SAP1602E-A-K9 | Aironet | Catalyst 2960 X Series | Catalyst 2960 XR | Catalyst 2960S | Catalyst 3560 | Catalyst 3560 G Series | Catalyst 3560G | Catalyst 3650 24 4X1G | Catalyst 3650 4X1G | Catalyst 9200L | Catalyst 9300 | Conversor | DS-9148S-K9 16G 48 | MDS 9148S | Meraki MR42 | Meraki MR46E | N3K-C31108TC-V | SWC2960DB1LA
        D-Link: DES-1008D
        Dahua: DH-IPC-EBW8842-AS | DH-IPC-HFW5442EN-Z | DH-SD6CE445XAN-HN | IPC-HDBW2431E-S-S2 | IPC-HFW1431T1-ZS-S4 | IPC-HFW5442E-ZE
        Dell: Compellent CT-SC | OptiPlex 7420 | PowerEdge R250 | PowerEdge R330 | PowerEdge R740
        Epson: M244A
        HP: 2530-48G | AF616A | LaserJet M506 | LaserJet Pro MFP 3103fd | LaserJet Pro MFP M127 | LaserJet Pro MFP M225 | LaserJet Pro MFP M227 | LCD8500 | Mini Core i5-10500T | MSA 2040 | MSA 2060 | OfficeJet Pro 8710 | ProLiant DL180 G6 | ProLiant DL180 Gen9 | ProLiant DL360 Gen9 | ProLiant DL360 Gen10 | ProLiant DL360 Gen11 | ProLiant DL360p | ProLiant DL380 G6 | ProLiant DL380 G7 | ProLiant DL380 Gen9 | ProLiant DL380 Gen10 | StorageWorks P430 | StoreEasy 1470 Performance | StoreEasy 1660 | TFT7600 | TFT7600 G2
        HPE Aruba: CX 6000 12G | CX 6000 R8N85A | CX 6200 48G
        Lenovo: DS2200
        MikroTik: RB850Gx2
        MSVM: MSVM
        Palo Alto: PA-440
        TP-Link: TL-MR6400 | TL-WR741ND | TL-WR840(ES)
        TRENDnet: TEW-432BRP | TK-207K | TK-407K | TPE-224WS
        Tripp Lite: B020-U08-19-K
        VDG:
        Xerox: 7835 | AltaLink C8155 | B315 MFP | C7030 | VersaLink C7130 MFP
        """;

    public static IEnumerable<(string Marca, string Modelo)> Iniciales()
    {
        foreach (var linea in Lista.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var partes = linea.Split(':', 2);
            var modelos = partes[1].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (modelos.Length == 0) yield return (partes[0], "");
            foreach (var m in modelos) yield return (partes[0], m);
        }
    }
}
