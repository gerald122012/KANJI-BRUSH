# Kanji Brush

Unity 6000.5.10f1 | XR Interaction Toolkit 3.5.1

## Iniciar
En Unity, espera la importacion y abre Kanji Brush > Abrir prueba de escritorio.
Pulsa Play y selecciona Game. El escenario se construye al iniciar Play.

## Explorar
Clic captura el mouse para mirar. WASD camina y Shift acelera. Esc libera el mouse.
Hay hojas de papel pegadas en los objetos. Al mirar una de cerca, su texto se
pone rojo y el panel dice que kanji es, como se lee y que significa.
E (o el boton Escribir) te pone frente a la hoja: escribes ahi mismo, de pie,
sobre el objeto. No hace falta mesa (solo la sala tiene una).
E/Esc o "Dejar de escribir" vuelve a explorar; el dibujo se conserva en esa hoja.

## Zonas y hojas
- Sala de practica (inicio): mesa con uno, dos y tres (N cambia) y la puerta (Mon).
- Jardin (abertura derecha): arbol sagrado (Ki), letrero del rio (Kawa),
  piedra frente a las montanas (Yama) y roca grande (Ishi).
- Patio del templo (abertura izquierda, torii): linterna de piedra (Hi),
  fuente de agua (Mizu), piedra del sol (Nichi) y piedra de la luna (Tsuki).
Antes de aprobar, la hoja muestra el kanji modelo. Al aprobar, muestra tu propio
kanji con un sello rojo (tu dibujo dura la sesion; la mejor nota se guarda).

## Ejemplo, grosor y revision
- Al empezar se dibuja el ejemplo en rojo, trazo por trazo, con el grosor real
  del pincel: entrada firme, cuerpo y final. El pincel 3D lo sigue y el medidor
  muestra la presion del ejemplo. V lo repite; un clic sobre el papel lo salta.
- Cada kanji elige su pincel recomendado (Fino, Mediano o Grueso).
- El panel explica como termina cada trazo:
  TOME (detener: frena y suelta), HARAI (barrido: afina con Shift hasta la punta)
  y HANE (gancho: afina rapido al final).
- La guia tenue tiene el mismo grosor y un punto rojo donde empieza cada trazo.
- Al completar los trazos se revisa solo (o Enter / Revisar): forma, sentido,
  orden y final de cada trazo. Puntuacion 0-100; aprobado desde 60.
  En VR no se revisa el final del trazo.
- Despues de revisar, cada trazo del modelo se pinta verde, naranja o rojo.
- Los kanji (trazos, finales y pincel) estan en KanjiLibrary.cs, la revision
  en StrokeReview.cs y las zonas en BrushStudio.World.cs.

## Diseno visual y sonido
- Atardecer: sol bajo y calido con sombras suaves, niebla ligera y cielo en
  degradado naranja-violeta (malla con colores, sin textura). Luna creciente.
- Postproceso minimo en escritorio: bloom suave, vineta y color calido.
  En VR queda apagado para no bajar los FPS.
- Texturas generadas por codigo (pequenas, 64-256 px): papel washi con fibras
  y bordes rasgados, madera oscura, piedra, yeso, cesped y agua con brillo.
- Torii rojo con kasagi curvo y faroles de papel. Los faroles (andon, chochin
  y linternas de piedra) se encienden al acercarte.
- Bambu en el jardin (combinado en 3 mallas) y dos cerezos con petalos de
  sakura (particulas ligeras, max. 140 por arbol).
- Interfaz tipo pergamino (colores tinta, rojo y papel). Al aprobar un kanji:
  salpicadura de tinta y el sello cae con un pequeno rebote.
- Sonidos generados por codigo: viento, agua (rio y fuente, en 3D), pincel al
  escribir y campana al aprobar.
- URP (Performance URP Config): sombras a 22 m con mapa de 2048, luces
  adicionales por pixel (max. 2 por objeto) para los faroles. La niebla no se
  elimina al compilar (GraphicsSettings, Fog stripping personalizado).
- Kanji Brush > Capturas de las zonas guarda imagenes de cada zona en Capturas/.
  Codigo: BrushStudio.Look.cs, BrushStudio.Sound.cs y BrushStudio.Ui.cs.

## Pintar con presion continua
El mouse no mide fuerza fisica; estas teclas simulan la carga sobre las cerdas:
- Mantener clic izquierdo: comenzar con un trazo grueso y moverlo sobre el papel.
- Mantener Shift izquierdo mientras pintas: levantar gradualmente y afinar el trazo.
- Soltar Shift sin soltar clic: recuperar gradualmente el grosor.
- Ctrl izquierdo: levantar mas rapido mientras continuas el movimiento.
- Soltar clic: separar del papel; no se agrega ningun remate automatico.
- Q/R: girar la orientacion del mechon sobre el papel.
- Botones Fino, Mediano y Grueso, o teclas 1/2/3: tamanos fijos 12/24/40.
- Mediano se selecciona al iniciar; cambiar pincel conserva lo dibujado.
- Deshacer ultimo trazo o Ctrl+Z: restaura el estado anterior (hasta 12 trazos).
- Kanji tenue para repasar: muestra u oculta la guia sin modificar la tinta.
- C: borrar. N: siguiente kanji (en la mesa de la sala).

Ejercicio: manten clic y arrastra para formar el cuerpo ancho.
Sin soltar clic, manten Shift y continua moviendo para afinar la cola.
Al ver una punta fina, suelta clic. Mira el indicador de presion del panel.
Para empezar directamente fino, manten Shift antes de apoyar el pincel.
Para una terminacion marcada, detente con presion y suelta clic.

La huella es asimetrica y orientable, con hombros comprimidos, textura de tinta
y cerdas que se abren y doblan. El giro y la presion se interpolan durante
el recorrido para evitar saltos entre muestras. No se simula cada cerda individual.

## VR
Abre Kanji Brush > Abrir prueba VR y configura OpenXR para el visor del profesor.
Se reutiliza el rig con controladores de la plantilla; la vista sigue al visor.
Agarra la brocha: bajarla hacia el plano aumenta la presion aproximada;
levantarla mientras avanzas afina el trazo. La inclinacion orienta la huella.
Toca BORRAR o SIGUIENTE con la punta; en VR SIGUIENTE recorre los 12 kanji en la mesa de la sala.
En el borde delantero tambien hay botones Fino, Mediano, Grueso y DESHACER.
La escena VR necesita validacion con el visor real; no se ha probado en hardware.

## Validacion y limites
Scripts compilados con las bibliotecas locales de Unity. Dinamica de presion
verificada a 30, 60 y 120 FPS: al levantar, el radio disminuye de 49.75 a 1.49
pixeles con tamano 34. La apariencia y comodidad necesitan prueba en Game.
La revision compara con el modelo mostrado; no reconoce kanji libres. Solo se guarda la mejor puntuacion.

## Equipo
Todos deben usar exactamente Unity 6000.5.10f1 y clonar el mismo repositorio.
Versionar Assets con sus .meta, Packages y ProjectSettings. Excluir Library,
Temp, Logs y UserSettings. Instalar Git LFS antes de descargar recursos grandes.
Coordinar la edicion de escenas para evitar que dos personas cambien la misma.
Antes de entregar, agregar BrushVR a las escenas de compilacion y probar con visor.


La guia de repaso usa el kanji de la hoja donde estas escribiendo.
La guia se compone aparte de la tinta, por lo que deshacer no la borra.
Borrar el papel o cambiar de modelo limpia el historial de trazos.
