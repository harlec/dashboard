-- ================================================
--  seed_inventario_personas.sql
--  Carga de responsables desde docs/info (info de usuarios.xlsx cruzado con software.xlsx por correo/nombre).
--  Idempotente: no repite quien ya existe (mismo correo, o mismo nombre y tipo). No guarda DNI.
--  Requiere migration_inventario.sql y migration_inventario_grupos.sql.
-- ================================================
USE red;
GO
SET NOCOUNT ON;
DECLARE @t TABLE (Apellidos NVARCHAR(100), Nombres NVARCHAR(100), CodigoSap NVARCHAR(50), Area NVARCHAR(100), Puesto NVARCHAR(100),
                  Correo NVARCHAR(100), Sede NVARCHAR(20), Activo BIT, EsGrupo BIT, Integrantes NVARCHAR(2000));
INSERT INTO @t VALUES
  (N'Alvarez Perez',N'Jorge Carlos Manuel',N'6000000781',NULL,N'Conductor Ejecutivo',N'jorge.alvarez@aunor.pe',N'LIM',1,0,NULL),
  (N'Arias Mesía',N'José Eduardo',N'6000000327',N'Gerencia Técnica',N'Especialista Senior de Estudios y Planeamiento',N'jose.arias@aunor.pe',N'LIM',1,0,NULL),
  (N'Cáceres Cuzzi',N'Jorge',N'6000001886',NULL,N'Gerente Senior de Finanzas',N'jorge.caceres@aunor.pe',N'LIM',1,0,NULL),
  (N'Chumacero Santivañez',N'Joel Jonatan',N'6000000473',N'Administración',N'Especialista de Compras',N'joel.chumacero@aunor.pe',N'LIM',1,0,NULL),
  (N'Coronado Dávila',N'Angelica del Carmen',N'6000001787',N'Gerencia Jurídica',N'Asistente Juridico',N'angelica.coronado@aunor.pe',N'LIM',1,0,NULL),
  (N'De Lama Ramírez',N'Gemma Del Rosario',N'6000000482',N'Planeación y Control de Gestión',N'Controller',N'gemma.delama@aunor.pe',N'LIM',1,0,NULL),
  (N'Diaz Da Silva',N'Alvaro Gabriel',N'6000000741',N'Administración',N'Asistente de Compras',N'alvaro.diaz@aunor.pe',N'LIM',1,0,NULL),
  (N'Diaz García',N'Diego Franco',N'6000000889',N'Finanzas',N'Analista de Control Financiero',N'diego.diaz@aunor.pe',N'LIM',1,0,NULL),
  (N'Escobar Caipo',N'Víctor Augusto',N'6000000494',N'Administración',N'Líder de Administración',N'victor.escobar@aunor.pe',N'LIM',1,0,NULL),
  (N'Espinoza Calderón',N'Cinthya Del Pilar',N'6000000497',N'Contabilidad',N'Analista Senior de Contabilidad',N'cinthya.espinoza@aunor.pe',N'LIM',1,0,NULL),
  (N'Flores Ortega',N'Edson Wolfang Manuel',N'6000001832',NULL,N'Conductor Ejecutivo',N'manuel.flores@aunor.pe',N'LIM',0,0,NULL),
  (N'Galindo Cieza',N'Alejandro Leomart',N'6000000753',NULL,N'Conductor Ejecutivo',N'alejandro.galindo@aunor.pe',N'LIM',1,0,NULL),
  (N'García Garay',N'Oscar Dino',N'6000000512',N'Tecnología de Información',N'Analista de Sistemas',N'oscar.garcia@aunor.pe',N'LIM',1,0,NULL),
  (N'Goicochea Lugo',N'Edwin Daniel',N'6000000752',N'Finanzas',N'Líder de Finanzas',N'edwin.goicochea@aunor.pe',N'LIM',1,0,NULL),
  (N'Gonzáles Montes',N'Roy Oliver',N'6000000520',N'Contabilidad',N'Asistente de Contabilidad',N'roy.gonzales@aunor.pe',N'LIM',1,0,NULL),
  (N'Guardia Campos',N'Pedro Luis',N'6000000723',N'Finanzas',N'Analista de Tesorería',N'pedro.guardia@aunor.pe',N'LIM',1,0,NULL),
  (N'Guevara Oré',N'Guissella Isabel',N'6000001782',N'Personas y Cultura',N'Analista Senior de Nominas',N'guissella.guevara@aunor.pe',N'LIM',1,0,NULL),
  (N'Huambachano Rubiños',N'Consuelo Giuliana',N'6000000527',N'Gerencia Jurídica',N'Director Jurídico',N'giuliana.huambachano@aunor.pe',N'LIM',1,0,NULL),
  (N'Jauregui Joma',N'Fiorella Tarcila',N'6000000276',N'Personas y Cultura',N'Especialista de Desarrollo de Talento',N'fiorella.jauregui@aunor.pe',N'LIM',1,0,NULL),
  (N'Juarez Quichiz',N'Juan Carlos',N'6000000701',N'Gerencia Jurídica',N'Líder Juridico',N'juan.juarez@aunor.pe',N'LIM',1,0,NULL),
  (N'Maguiña Figueroa',N'Omayra Priscila',N'6000000290',N'Gerencia Técnica',N'Gerente Técnico',N'omayra.maguina@aunor.pe',N'LIM',1,0,NULL),
  (N'Mesta Flores',N'Jhon Jesús Aaron',N'6000000308',N'Personas y Cultura',N'Analista de Personas y Cultura',N'jhon.mesta@aunor.pe',N'LIM',1,0,NULL),
  (N'Montero Cevallos',N'Ricardo Arturo',N'6000001936',N'Gerencia Jurídica',N'Líder de Gestión Contractual',N'ricardo.montero@aunor.pe',N'LIM',0,0,NULL),
  (N'Palomino Doloriert',N'Alvaro Enrique',N'6000000342',N'Contabilidad',N'Analista de Contabilidad',N'alvaro.palomino@aunor.pe',N'LIM',1,0,NULL),
  (N'Parco Vilela',N'Jan Carlos',N'6000000918',N'Planeación y Control de Gestión',N'Líder de Planeamiento y Control de Gestión',N'jan.parco@aunor.pe',N'LIM',1,0,NULL),
  (N'Paredes Farias De Portugal',N'Patricia',N'6000001836',N'Dirección General de Concesión',N'Asistente Ejecutivo',N'patricia.paredes@aunor.pe',N'LIM',0,0,NULL),
  (N'Perez Ramirez',N'Juan Carlos',N'6000000820',N'Administración',N'Conductor',N'juan.perezr@aunor.pe',N'LIM',1,0,NULL),
  (N'Ponciano Segura',N'Daphne Luciana',N'6000001765',N'Planeación y Control de Gestión',N'Analista de Planeamiento y Control de Gestión',N'daphne.ponciano@aunor.pe',N'LIM',1,0,NULL),
  (N'Quevedo Castillo',N'Paola Yessenia',N'6000000353',N'Administración',N'Analista de Administración',N'paola.quevedo@aunor.pe',N'LIM',1,0,NULL),
  (N'Risco Beteta',N'Victor Angel',N'6000000734',N'Finanzas',N'Asistente de Tesorería',N'victor.risco@aunor.pe',N'LIM',1,0,NULL),
  (N'Rodríguez Luna',N'Franco Andre',N'6000000885',N'Gerencia Jurídica',N'Analista Jurídico',N'franco.rodriguez@aunor.pe',N'LIM',1,0,NULL),
  (N'Rodríguez Romero',N'Roger Sandro',N'6000000379',N'Tecnología de Información',N'Líder de Sistemas',N'roger.rodriguez@aunor.pe',N'LIM',1,0,NULL),
  (N'Santana Ferrin',N'Hernan Dario',N'5000091495',N'Dirección General de Concesión',N'Director Ejecutivo de la Unidad de Negocio',N'hernan.santana@aunor.pe',N'LIM',1,0,NULL),
  (N'Servellon Riva',N'Andrea',N'6000000748',N'Sostenibilidad',N'Líder de Sostenibilidad',N'andrea.servellon@aunor.pe',N'LIM',1,0,NULL),
  (N'Takehara Mori',N'Luis Eduardo',N'6000000404',N'Contabilidad',N'Líder de Contabilidad',N'luis.takehara@aunor.pe',N'LIM',1,0,NULL),
  (N'Tarazona Valenzuela',N'Lily Yuviza',N'6000000407',N'Administración',N'Analista de Compras',N'yuviza.tarazona@aunor.pe',N'LIM',0,0,NULL),
  (N'Cruz Licera',N'Jeison Alejandro',NULL,N'Gerencia Técnica',N'Especialista de Proyectos',N'jeison.cruz@aunor.pe',N'LIM',0,0,NULL),
  (N'Chiroque Viera',N'Angel Gabriel',NULL,N'Técnica',N'Especialista de Proyectos',N'gabriel.chiroque@aunor.pe',N'NCH',0,0,NULL),
  (N'Acosta Begazo',N'Mavi',NULL,N'Contabilidad',N'Practicante de Contabilidad',N'mavi.ab.bec@aunor.pe',N'LIM',1,0,NULL),
  (N'Diaz Beingolea',N'Luis Fernando',NULL,N'Personas y Cultura',N'Analista de Desarrollo de Talento',N'luis.diazbe@aunor.pe',N'LIM',1,0,NULL),
  (N'Hilario Samaniego',N'María Del Rosario',NULL,N'Finanzas',N'Analista de Tesorería',N'maria.hilario@aunor.pe',N'LIM',1,0,NULL),
  (N'Cortéz Nuñez',N'Adherly Yamil',NULL,N'Técnica',N'Especialista Sr de Gestión de Obra',N'adherly.cortez@aunor.pe',N'LIM',1,0,NULL),
  (N'Garcia Arista',N'Jack Lenin',NULL,NULL,NULL,N'lenin.garcia@aunor.pe',N'NCH',1,0,NULL),
  (N'Oliveros Zapata',N'Grace Angely',NULL,NULL,N'Asistente de Personas y Cultura',N'grace.oliveros@aunor.pe',N'NCH',1,0,NULL),
  (N'Polo Alayo',N'Ruth Stefany',NULL,N'Personas y Cultura',N'Asistente Social',N'ruth.polo@aunor.pe',N'NCH',0,0,NULL),
  (N'Temple Aguilar',N'Jorge Luis',NULL,NULL,NULL,N'jorge.temple@aunor.pe',N'NCH',1,0,NULL),
  (N'Lozada Tirado',N'Juan Antonio',NULL,NULL,NULL,N'juan.lozada@aunor.pe',N'NCH',1,0,NULL),
  (N'Aquino Cabrera',N'Yesy Maribel',NULL,NULL,N'Asistente de Asuntos Sociales',N'yesy.aquino@aunor.pe',N'NCH',1,0,NULL),
  (N'Pelaes Argomedo',N'Max Dickerson',NULL,NULL,N'Analista de Sostenibilidad',N'max.pelaes@aunor.pe',N'NCH',1,0,NULL),
  (N'Tellez García',N'Jaime Diego',NULL,NULL,N'Especialista de Sostenibilidad',N'jaime.tellez@aunor.pe',N'NCH',1,0,NULL),
  (N'León Baltodano',N'Alexander Jacob',NULL,NULL,NULL,N'alexander.leon@aunor.pe',N'NCH',1,0,NULL),
  (N'Cardoza Cordova',N'Jonathan Alexzander',NULL,NULL,NULL,N'jonathan.cardoza@aunor.pe',N'NCH',1,0,NULL),
  (N'Alvines Arbaiza',N'Joan Fernando',NULL,NULL,NULL,N'joan.alvines@aunor.pe',N'NCH',1,0,NULL),
  (N'Reque Del Castillo',N'Katty Giomar',NULL,N'Técnica',N'Asistente De Oficina Tecnica',N'katty.reque@aunor.pe',N'NCH',0,0,NULL),
  (N'Cordova Palacios',N'Parker Stim',NULL,NULL,N'Analista de Mantenimiento Menor',N'parker.cordova@aunor.pe',N'NCH',1,0,NULL),
  (N'Guzmán Montenegro',N'Martín Jhair',NULL,NULL,N'Analista de Mantenimiento Menor',N'martin.guzman@aunor.pe',N'NCH',1,0,NULL),
  (N'Ferreyra Godinez',N'Fernando Orestes',NULL,NULL,NULL,N'fernando.ferreyra@aunor.pe',N'NCH',1,0,NULL),
  (N'Perez Coba',N'Rosmelin Maritza',NULL,NULL,N'Secretaria',N'rosmelin.perez@aunor.pe',N'NCH',1,0,NULL),
  (N'Flores Lutgardo',N'Diego Alberto',NULL,NULL,NULL,N'diego.flores@aunor.pe',N'NCH',1,0,NULL),
  (N'Vega Bravo',N'Grecya Carolyn',NULL,NULL,N'Analista de Seguridad Vial',N'grecya.vega@aunor.pe',N'NCH',1,0,NULL),
  (N'Gamarra Galvez',N'Rodrigo',NULL,NULL,NULL,N'rodrigo.gamarra@aunor.pe',N'NCH',1,0,NULL),
  (N'Velásquez Chero',N'Jaime Dennys',NULL,NULL,NULL,N'jaime.velasquez@aunor.pe',N'NCH',1,0,NULL),
  (N'Orosco Martinez',N'Richard Ernesto',NULL,NULL,NULL,N'richard.orosco@aunor.pe',N'NCH',1,0,NULL),
  (N'López Coello',N'Camila Angelica',NULL,NULL,NULL,N'camila.lopez@aunor.pe',N'NCH',1,0,NULL),
  (N'Alva Reyes',N'Keysi',NULL,NULL,NULL,N'keysi.alva@aunor.pe',N'NCH',1,0,NULL),
  (N'Quispe Rivera',N'Hugo Emilio',NULL,NULL,NULL,N'hugo.quispe@aunor.pe',N'NCH',1,0,NULL),
  (N'Tirado Morales',N'Víctor Enrique',NULL,NULL,NULL,N'victor.tiradom@aunor.pe',N'NCH',1,0,NULL),
  (N'Crisanto Aguirre',N'Jason',NULL,NULL,NULL,N'jason.crisanto@aunor.pe',N'NCH',1,0,NULL),
  (N'Salinas Beltran',N'Natalin',NULL,NULL,NULL,N'natalin.salinas@aunor.pe',N'NCH',1,0,NULL),
  (N'Ordoñez Aponte',N'Sheyla Stefany',NULL,NULL,NULL,N'sheyla.ordonez@aunor.pe',N'NCH',1,0,NULL),
  (N'Vilcherres Espejo',N'Daniel Eduardo',NULL,NULL,NULL,N'daniel.vilcherres@aunor.pe',N'NCH',1,0,NULL),
  (N'Ramirez Romero',N'Carlos',NULL,N'Operaciones',N'Administrador de Contratos',N'carlos.ramirez@aunor.pe',N'NCH',0,0,NULL),
  (N'Beltrán Tolentino',N'Pablo',NULL,N'Administración',N'Tecnico De Almacen',N'pablo.beltran@aunor.pe',N'NCH',0,0,NULL),
  (N'Rodríguez Saavedra',N'Andy Antony',NULL,NULL,NULL,N'andy.rodriguez@aunor.pe',N'NCH',1,0,NULL),
  (N'Talancha Muñoz',N'Cristopher',NULL,N'Administración',N'Analista Senior De Administracion',N'cristopher.talancha@aunor.pe',N'NCH',1,0,NULL),
  (N'Moreno Torres',N'Rómulo Alberto',NULL,NULL,NULL,N'romulo.moreno@aunor.pe',N'NCH',1,0,NULL),
  (N'Leon Iparraguirre',N'Mayra Elizabeth',NULL,N'Contabilidad',N'Analista de Contabilidad B',N'mayra.leon@aunor.pe',N'NCH',1,0,NULL),
  (N'Reategui Garcia',N'Lady Dyanne Solanghe',NULL,N'Planeación y Control de Gestión',N'Analista De Control De Gestion',N'dyanne.reategui@aunor.pe',N'NCH',1,0,NULL),
  (N'Trejo Celestino',N'John Robert',NULL,N'Planeación y Control de Gestión',N'Asistente De Sistema Integrado De Gestion',N'john.trejo@aunor.pe',N'NCH',1,0,NULL),
  (N'Dhaga Venegas',N'Leyla Lissett',NULL,N'Finanzas',N'Asistente de Tesorería',N'leyla.dhaga@aunor.pe',N'NCH',1,0,NULL),
  (N'Chacón Villena',N'Carlos César',NULL,NULL,NULL,N'carlos.chacon@aunor.pe',N'NCH',1,0,NULL),
  (N'Kong Magallanes',N'Arturo',NULL,NULL,NULL,N'arturo.kong@aunor.pe',N'NCH',1,0,NULL),
  (N'Cabanillas Arriaga',N'Ronald Kris',NULL,N'Safety',N'Medico Ocupacional',N'ronald.cabanillas@aunor.pe',N'NCH',1,0,NULL),
  (N'Durand Matta',N'Estefany',NULL,NULL,N'Analista de Mantenimiento',N'estefany.durand@aunor.pe',N'HUA',0,0,NULL),
  (N'Alejos Mendez',N'Edwin Omar',NULL,NULL,NULL,N'edwin.alejos@aunor.pe',N'HUA',0,0,NULL),
  (N'Farroñan Flores',N'Jose Roberto',NULL,NULL,NULL,N'jose.farronan@aunor.pe',N'NCH',1,0,NULL),
  (N'Castro Mena',N'Denis Alonso',NULL,NULL,NULL,N'denis.castro@aunor.pe',N'NCH',1,0,NULL),
  (N'Del Rio Ortiz',N'Jhonathan Fhrancisco',NULL,NULL,NULL,N'jhonathan.delrio@aunor.pe',N'NCH',1,0,NULL),
  (N'García Villar',N'Carlos Guillermo',NULL,NULL,NULL,N'carlos.garcia@aunor.pe',N'NCH',1,0,NULL),
  (N'Polo Requena',N'Juan Carlos',NULL,NULL,NULL,N'juan.polo@aunor.pe',N'NCH',1,0,NULL),
  (N'Paz Puerta',N'Jose Arturo',NULL,NULL,NULL,N'arturo.paz@aunor.pe',N'NCH',1,0,NULL),
  (N'Mellado Muñoz',N'Alvaro',NULL,NULL,NULL,N'alvaro.mellado@aunor.pe',N'NCH',1,0,NULL),
  (N'Lauri Alvarez',N'Juan Faustino',NULL,NULL,NULL,N'juan.lauri@aunor.pe',N'NCH',1,0,NULL),
  (N'Minaya Gambini',N'Rodolfo',NULL,NULL,NULL,N'rodolfo.minaya@aunor.pe',N'NCH',1,0,NULL),
  (N'Chang Jara',N'Celeste María',NULL,N'Operaciones',N'Asistente de Operaciones',N'celeste.aunor@aunor.pe',N'NCH',0,0,NULL),
  (N'Espinoza Laureano',N'Nicole Pamela',NULL,NULL,N'Analista de Mantenimiento Menor',N'nicole.espinoza@aunor.pe',N'NCH',1,0,NULL),
  (N'Romero Santos',N'Hugo Alonso',NULL,NULL,N'Asistente de sistemas',N'hugo.romero@aunor.pe',N'NCH',1,0,NULL),
  (N'Vásquez Plasencia',N'Héctor José',NULL,N'Operaciones',N'Analista de Operaciones',N'hector.vasquez@aunor.pe',N'NCH',1,0,NULL),
  (N'Cruz Luis',N'Eliane Stefany',NULL,NULL,N'Practicante de Sostenibilidad',N'eliane.cl.bec@aunor.pe',N'NCH',1,0,NULL),
  (N'Cisneros Flores',N'Cristhian Edwar',NULL,N'Safety',N'Operador de Riesgos Laborales',N'cristhian.cisneros@aunor.pe',N'NCH',1,0,NULL),
  (N'Obregon Blas',N'Stefani',NULL,N'Legal',N'Asistente de Atención al Usuario',NULL,N'NCH',1,0,NULL),
  (N'Castillo Roca',N'José Emilio',NULL,N'Administración',N'Auxiliar de Administracion',N'jose.castillo@aunor.pe',N'NCH',1,0,NULL),
  (N'Pampa Tarazona',N'Kelvin Daniel',NULL,N'Operaciones',N'Analista de operaciones',N'kelvin.pampa@aunor.pe',N'NCH',1,0,NULL),
  (N'Rezkala Milla',N'Jorge',NULL,N'Safety',N'Operador de Riesgos Laborales',N'jorge.rezkala@aunor.pe',N'NCH',1,0,NULL),
  (N'Portilla Villavicencio',N'Asunción',NULL,NULL,N'Jeje de cuadrilla - Cuadrilla 01',N'asuncion.portilla@aunor.pe',NULL,1,0,NULL),
  (N'Armas Estrada',N'César Abel',NULL,NULL,N'Jefe de Cuadrilla C-2 - Cuadrilla 02',N'cesar.armas@aunor.pe',NULL,1,0,NULL),
  (N'Namuche Chang',N'Jorge Manuel Yashiro',NULL,N'Mantenimiento',N'Jefe de Cuadrilla C-3 - Cuadrilla 03',N'jorge.namuche@aunor.pe',NULL,1,0,NULL),
  (N'Burga Pezo',N'Teddy Guillermo',NULL,N'Mantenimiento',N'Jefe de Cuadrilla C-4 - Cuadrilla 04',N'teddy.burga@aunor.pe',NULL,1,0,NULL),
  (N'Torres Ulloa',N'Deivi Jesus',NULL,NULL,N'Jefe de Cuadrilla - Cuadrilla 05',N'deivi.torres@aunor.pe',NULL,1,0,NULL),
  (N'Alfaro Castillo',N'Carlos Renato',NULL,N'Mantenimiento',N'Jefe de Cuadrilla C-5 - Cuadrilla 05',N'carlos.alfaro@aunor.pe',NULL,1,0,NULL),
  (N'Azabache Reyes',N'Oscar Alexander',NULL,NULL,N'Jefe de Cuadrilla C-7 - Cuadrilla 07',N'oscar.azabache@aunor.pe',NULL,1,0,NULL),
  (N'Flores De Paz',N'Edson Alexis',NULL,N'Mantenimiento',N'Jefe de Cuadrilla C-8 - Cuadrilla 08',NULL,NULL,0,0,NULL),
  (N'Jefes de Plaza - Virú',N'',NULL,NULL,NULL,NULL,N'VIR',1,1,N'Juan Gustavo Iglesias Alva
Carmen Yacel Ventura Zavaleta
Silvia Patricia Lezama Arias
Mirtha Amparo Ramirez Cabrera'),
  (N'Jefes de Plaza - Santa',N'',NULL,NULL,NULL,NULL,N'SAN',1,1,N'Luis Elvis Verastegui Ramirez
Mónica Gabriela Portalatino Molero
Fabrizzio Anthony Correa Alva
Lucy Trinida Guillen Sanchez'),
  (N'Jefes de Plaza - Huarmey',N'',NULL,NULL,NULL,NULL,N'HUA',1,1,N'Kathy Evelyn Flores Vergara
Zaida Mencia Montes Changa
Jorge Hector Mota Mota
Eileen Lisset Whu Huaranga'),
  (N'Jefes de Plaza - Fortaleza',N'',NULL,NULL,NULL,NULL,N'FOR',1,1,N'Marcos Antonio Garcia Pereda
Marianela Marina Rivera Ramirez
Zoila Del Carmen Casapia Vargas
Malena Eliany Villanueva Calle'),
  (N'Jefes de Plaza - Vesique',N'',NULL,NULL,NULL,NULL,N'402',1,1,N'Kiara Yolanda Castro Ugaz
Keren Baigorria Longobardi
Maili Lavado Contreras
Liz Milagros Casio'),
  (N'CCO Lima 1',N'',NULL,NULL,NULL,NULL,N'LIM',1,1,NULL),
  (N'CCO Lima 2',N'',NULL,NULL,NULL,NULL,N'LIM',1,1,NULL),
  (N'CCO Lima 3 VW',N'',NULL,NULL,NULL,NULL,N'LIM',1,1,NULL),
  (N'CCO Nchimbote 1',N'',NULL,NULL,NULL,NULL,N'NCH',1,1,NULL),
  (N'CAE 1',N'',NULL,NULL,NULL,NULL,N'NCH',1,1,NULL),
  (N'CAE 2',N'',NULL,NULL,NULL,NULL,N'NCH',1,1,NULL),
  (N'CCO Lima 4',N'',NULL,NULL,NULL,NULL,N'LIM',1,1,NULL),
  (N'CCO Lima 5',N'',NULL,NULL,NULL,NULL,N'LIM',1,1,NULL),
  (N'CCO Lima 6 Ex VW',N'',NULL,NULL,NULL,NULL,N'LIM',1,1,NULL),
  (N'CCO Nchimbote 2 VW',N'',NULL,NULL,NULL,NULL,N'NCH',1,1,NULL),
  (N'CAE 3 VW',N'',NULL,NULL,NULL,NULL,N'NCH',1,1,NULL),
  (N'CAE 4 VW',N'',NULL,NULL,NULL,NULL,N'NCH',1,1,NULL),
  (N'Patrulla Móvil - Huarmey',N'',NULL,NULL,NULL,NULL,N'HUA',1,1,N'Franco Melgarejo
Hamilton Gomero
Aguilar Obregón
Kelsen Valdiviezo'),
  (N'Patrulla Móvil - Km. 402',N'',NULL,NULL,NULL,NULL,N'402',1,1,N'Luis Alberto Alarcon Vega
Jhon Abraham Castillo Rosales
Jorge Arturo Seminario Matienzo
Cesar Fausto Velasquez Ramirez'),
  (N'Patrulla Móvil - Virú',N'',NULL,NULL,NULL,NULL,N'VIR',1,1,N'Miguel Angel Guevara Quezada
Manuel Norberto Rodriguez Babilonia
Oscar Ruben Urcia Reyes
Pedro Pablo Montero Gallo'),
  (N'Portilla Crisologo',N'Ricardo',NULL,NULL,N'Operador De Camion Multifuncion',NULL,NULL,1,0,NULL),
  (N'Vasquez Juan De Dios',N'Andres Braulio',NULL,NULL,N'Operador de Minicargador',NULL,NULL,1,0,NULL),
  (N'Gamboa González',N'Walter',NULL,NULL,N'Operador de Barredora',NULL,NULL,1,0,NULL),
  (N'PNP - Virú',N'',NULL,NULL,NULL,NULL,N'VIR',1,1,NULL),
  (N'PNP - Huarmey',N'',NULL,NULL,NULL,NULL,N'HUA',1,1,NULL),
  (N'PNP - Fortaleza',N'',NULL,NULL,NULL,NULL,N'FOR',1,1,NULL),
  (N'PNP - Vesique',N'',NULL,NULL,NULL,NULL,N'402',1,1,NULL),
  (N'Grúas Pesado - Huarmey',N'',NULL,NULL,NULL,NULL,N'HUA',1,1,N'Bayona Chero Juan Felix
Lazaro Hinostroza Jose Alfredo
Mejia Aguilar Miguel Antonio
Norabuena Castillo Edgar Jhon'),
  (N'Grúas Liviano - Huarmey',N'',NULL,NULL,NULL,NULL,N'HUA',1,1,N'Deivi Villanueva
Alinder Pinedo
Cristian Maldonado
Jorge Salazar'),
  (N'Grúas Pesado - Km. 402',N'',NULL,NULL,NULL,NULL,N'402',1,1,N'Bustamante Elio
Gonzales Giancarlo
Gonzales Mauro
Simón Cesar'),
  (N'Grúas Liviano - Km. 402',N'',NULL,NULL,NULL,NULL,N'402',1,1,N'Pedro Francisco Castañeda Melendez
Luis Enrique Abanto Vega
Miguel Angel Flores Ramirez
Wilmer Roberto Pelaez Meza'),
  (N'Grúas Liviano - Virú',N'',NULL,NULL,NULL,NULL,N'VIR',1,1,N'Javier Santos Carbajal Naves
Roger Santiago Castillo Torres
Fernando Carranza Goicochea
Percy German Marin Florian'),
  (N'Cruz Tarrillo',N'Exequiel',NULL,NULL,N'Operador de Equipo Multifunción - Cuadrilla 02',NULL,NULL,1,0,NULL),
  (N'Chucos Hurtado',N'Luis Miguel',NULL,NULL,N'Operador de Equipo Multifunción - Cuadrilla 03',NULL,NULL,1,0,NULL),
  (N'Cruz Farromeque',N'Marden Martin',NULL,NULL,N'Operador de Equipo Multifunción - Cuadrilla 04',NULL,NULL,1,0,NULL),
  (N'Paniagua Paredes',N'Luis Angel',NULL,NULL,N'Operador de Equipo Multifunción - Cuadrilla 05',NULL,NULL,1,0,NULL),
  (N'Vasquez Castillo',N'Omar Esmith',NULL,NULL,N'Operador de Equipo Multifunción - Cuadrilla 06',NULL,NULL,1,0,NULL),
  (N'Mendocilla Cabrera',N'Robin',NULL,NULL,N'Operador de Equipo Multifunción - Cuadrilla 07',NULL,NULL,1,0,NULL),
  (N'Fernandez Briceño',N'Ignacio',NULL,NULL,N'Operador de Equipo Multifunción - Cuadrilla 08',NULL,NULL,1,0,NULL),
  (N'CAE Nvo. Chimbote',N'',NULL,NULL,NULL,NULL,N'NCH',1,1,N'Zoila Beatriz Capristano Rodriguez
Betsi Beatriz Arroyo Sagastegui
Youbithza Teodorita Jara Vega
Sharin Margot Estrada Contreras'),
  (N'Médicos - Km. 402',N'',NULL,NULL,NULL,NULL,N'402',1,1,N'Morayma Linan Carcamo Valverde
Luis Alejandro Gutierrez Castillo
Katherine Naile Rodriguez Rengifo
Jose Martinez Velasquez'),
  (N'Médicos - Huarmey',N'',NULL,NULL,NULL,NULL,N'HUA',1,1,N'Katherine Hadira Palacios Huaman
Maria Julliana Quiroz Flores
Roger Esteban Regalado Panana
Adali Yaneiris Diaz Chirel'),
  (N'Médicos - Virú',N'',NULL,NULL,NULL,NULL,N'VIR',1,1,N'Iyammar Ninibet Martinez Cadiz
Alberto Johanz Zamora Larrea
Percy Alexander Moreno Briones
Frank Edison Giraldo Bernuy');

INSERT INTO dbo.InvPersona (EsGrupo, Integrantes, Apellidos, Nombres, CodigoSap, Area, Puesto, Correo, SedeId, Activo)
SELECT t.EsGrupo, t.Integrantes, t.Apellidos, t.Nombres, t.CodigoSap, t.Area, t.Puesto, t.Correo, s.Id, t.Activo
FROM @t t LEFT JOIN dbo.InvSede s ON s.Codigo = t.Sede
WHERE NOT EXISTS (SELECT 1 FROM dbo.InvPersona p WHERE p.EsGrupo = t.EsGrupo
      AND ((t.Correo IS NOT NULL AND p.Correo = t.Correo) OR (p.Apellidos = t.Apellidos AND p.Nombres = t.Nombres)));
PRINT 'seed_inventario_personas.sql OK: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' responsables nuevos';
GO
