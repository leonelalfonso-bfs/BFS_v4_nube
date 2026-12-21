namespace Bfs.Core;

public static class ConfigKeys
{
    public const string Aduana = "aduana";
    public const string Contenedores = "contenedores";
    public const string TaraConocida = "tara_conocida";
    public const string TaraPallets = "tara_pallets";

    /// <summary>
    /// Tara conocida sumando la del acoplado (cosecha: cualquier camión con cualquier acoplado). Cada unidad tiene su tara
    /// y la de la pesada es camión + acoplado. Apagada: la tara es solo la de la patente del chasis, como en la 3.x.
    /// </summary>
    public const string TaraAcoplado = "tara_acoplado";

    /// <summary>Pesada de campaña (cosecha): modo aparte con tara de camión + acoplado y solo los datos de la cosecha (con Finca).</summary>
    public const string Campana = "campana";
    public const string Termica = "termica";
    public const string TermicaImpresora = "termica_impresora";
    public const string TermicaAncho = "termica_ancho";
    public const string IngresoManual = "ingreso_manual";

    /// <summary>Número de este puesto (1-99). Va adelante del número de ticket.</summary>
    public const string Puesto = "puesto";

    /// <summary>Solo se captura peso de la balanza cuando está estable.</summary>
    public const string ExigirEstable = "exigir_estable";

    /// <summary>Carpeta (otro disco o carpeta de red) donde se mantiene una copia de la base.</summary>
    public const string EspejoCarpeta = "espejo_carpeta";
    public const string EspejoUltimo = "espejo_ultimo";
    public const string EspejoError = "espejo_error";

    /// <summary>Carpeta donde se guarda el Excel de pesadas de cada mes, actualizado con cada cambio (ej. la de Google Drive). Vacío = apagado.</summary>
    public const string ExcelCarpeta = "excel_carpeta";
    public const string ExcelUltimo = "excel_ultimo";
    public const string ExcelError = "excel_error";

    /// <summary>Hasta qué cambio de pesadas (ModificadoEn, ISO) ya está escrito en los Excel de la carpeta.</summary>
    public const string ExcelHasta = "excel_hasta";

    /// <summary>Hash de la clave que pide el ingreso manual de peso (la 3.x la guardaba en texto plano).</summary>
    public const string ClaveManualHash = "clave_manual_hash";

    /// <summary>"true": tickets solo con número ("78271") en vez de "01-000001". Pensado para un solo puesto.</summary>
    public const string TicketSoloNumero = "ticket_solo_numero";

    /// <summary>Hash de la clave que pide la corrección de datos de una pesada.</summary>
    public const string ClaveCorreccionHash = "clave_correccion_hash";

    /// <summary>Hash de la clave que pide borrar un registro de un catálogo. Vacía = sin clave.</summary>
    public const string ClaveBorradoHash = "clave_borrado_hash";

    /// <summary>Escenario de aduana fijo para todas las operaciones; vacío = lo elige el operador.</summary>
    public const string AduanaEscenario = "aduana_escenario";

    /// <summary>"true": en Pesaje se puede pesar en partes (balanza corta: chasis y acoplado por separado).</summary>
    public const string PesajePartes = "pesaje_partes";

    /// <summary>"true": en Pesaje se puede pesar por ejes, con control de los límites de Vialidad.</summary>
    public const string PesajeEjes = "pesaje_ejes";

    /// <summary>"dos": entrada y salida (cada una puede ir por ejes, hay neto). "una": una sola pasada por ejes (control de carga).</summary>
    public const string EjesPasadas = "ejes_pasadas";

    /// <summary>"aviso": el exceso se avisa en pantalla. "ticket": además se marca en el ticket.</summary>
    public const string EjesExceso = "ejes_exceso";

    /// <summary>Límites por tipo de grupo de ejes, JSON {tipo: kg}; lo que falte usa <see cref="TiposEje"/>.</summary>
    public const string EjesLimites = "ejes_limites";

    /// <summary>Peso total máximo del vehículo, en kg.</summary>
    public const string EjesLimiteTotal = "ejes_limite_total";

    public const string AduanaCodigo = "aduana_codigo";
    public const string AduanaLot = "aduana_lot";
    public const string AduanaHabilitacion = "aduana_habilitacion";
    public const string AduanaCertificado1 = "aduana_certificado_1";
    public const string AduanaCertificado1Vence = "aduana_certificado_1_vence";
    public const string AduanaCertificado2 = "aduana_certificado_2";
    public const string AduanaCertificado2Vence = "aduana_certificado_2_vence";
    public const string WormsEnabled = "worms_enabled";
    public const string WormsEndpoint = "worms_endpoint";
    public const string WormsApiKey = "worms_api_key";
    public const string WormsBalanza = "worms_balanza";
    public const string WormsTipoDefault = "worms_tipo_default";

    /// <summary>Ids de las empresas que envían a WORMS, separados por coma. Vacío = todas.</summary>
    public const string WormsEmpresas = "worms_empresas";

    /// <summary>"true": al corregir los datos de una pesada se vuelven a mandar sus eventos (WORMS guarda la última versión).</summary>
    public const string WormsReenviarCorrecciones = "worms_reenviar_correcciones";

    // API de BFS (formato propio, v1) para el sistema del cliente: envío automático y consulta.
    /// <summary>"true": cada pesada cerrada (y sus correcciones y anulación) se manda por POST a <see cref="ApiEnvioUrl"/>.</summary>
    public const string ApiEnvioHabilitado = "api_envio_habilitado";
    public const string ApiEnvioUrl = "api_envio_url";

    /// <summary>Nombre del header con la clave del sistema del cliente (por defecto X-Api-Key; "Authorization" para Bearer).</summary>
    public const string ApiEnvioHeader = "api_envio_header";
    public const string ApiEnvioClave = "api_envio_clave";

    /// <summary>"true": también se manda cada entrada apenas se registra (por defecto solo al cerrar).</summary>
    public const string ApiEnvioEntradas = "api_envio_entradas";

    /// <summary>"true": el sistema del cliente puede consultar las pesadas en /api/v1 con su API key.</summary>
    public const string ApiConsultaHabilitada = "api_consulta_habilitada";

    /// <summary>SHA-256 (hex) de la API key de consulta: la clave se muestra una sola vez al generarla.</summary>
    public const string ApiConsultaClaveHash = "api_consulta_clave_hash";
    public const string ClienteNombre = "cliente_nombre";
    public const string ScaleMode = "scale_mode";
    public const string ScalePort = "scale_port";
    public const string ScaleBaud = "scale_baud";
    public const string ScaleDataBits = "scale_databits";
    public const string ScaleStopBits = "scale_stopbits";
    public const string ScaleParity = "scale_parity";
    public const string ScaleProtocol = "scale_protocol";
    public const string ScaleExtract = "scale_extract";
    public const string FieldsJson = "fields_json";

    /// <summary>Solo en la nube: de qué portería vino la configuración y cuándo (JSON). Con esto la pantalla es de solo lectura.</summary>
    public const string ConfigOrigen = "config_origen";
    public const string TicketTitulo = "ticket_titulo";
    public const string TicketPie = "ticket_pie";
    public const string LogoFile = "logo_file";

    // Edición Inagro.

    /// <summary>Planta de esta instalación ("1: Alvear" / "2: Campana"). Va en cada pesada y a Centum.</summary>
    public const string InagroPlanta = "inagro_planta";

    /// <summary>Qué se imprime al cerrar una pesada: "preguntar", "ticket" o "remito" (remito preimpreso).</summary>
    public const string InagroImpresion = "inagro_impresion";

    /// <summary>"true": no se puede cerrar una pesada sin tanque (sección), que Centum necesita. En la entrada no se pide.</summary>
    public const string InagroTanqueObligatorio = "inagro_tanque_obligatorio";

    /// <summary>"true": no se puede cerrar una pesada sin número de análisis. En la entrada no se pide.</summary>
    public const string InagroAnalisisObligatorio = "inagro_analisis_obligatorio";

    /// <summary>Corrimiento del remito preimpreso en mm (positivo = a la derecha / hacia abajo), por si la impresora lo tira corrido.</summary>
    /// <summary>Marca de que las empresas ya tienen los códigos de sociedad de Centum (1 S.A., 2 S.R.L., 3 No vincula, 4 Otros).
    /// v2: la 4.0.36 había dejado S.A. y S.R.L. al revés, así que se vuelve a aplicar.</summary>
    public const string InagroSociedadesCentum = "inagro_sociedades_centum_v2";
    public const string InagroRemitoAjusteX = "inagro_remito_ajuste_x";
    public const string InagroRemitoAjusteY = "inagro_remito_ajuste_y";

    public const string CentumEnabled = "centum_enabled";

    /// <summary>Webhook que recibe las pesadas para Centum (en la 3.x, automate.gauchocode.com).</summary>
    public const string CentumEndpoint = "centum_endpoint";
    /// <summary>Automatización (placa Modbus, semáforos, barreras, sensores y cámaras): <see cref="ConfigAutomatizacion"/> en JSON.</summary>
    public const string AutomatizacionJson = "automatizacion_json";

    /// <summary>Marca que ya se ocultó una vez el selector de tipo (ingreso / egreso) en esta base.</summary>
    public const string TipoOcultoAplicado = "campos_tipo_oculto";
}
