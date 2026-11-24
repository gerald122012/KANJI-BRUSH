# Kanji Brush

Unity 6000.5.10f1 | XR Interaction Toolkit 3.5.1

## Iniciar
En Unity, espera la importacion y abre Kanji Brush > Abrir prueba de escritorio.
Pulsa Play y selecciona Game. El escenario se construye al iniciar Play.

## Explorar
Clic captura el mouse para mirar. WASD camina y Shift acelera.
Esc libera el mouse. Cerca de la mesa, E o Practicar abre la vista del papel.
En practica, E/Esc o Levantarse regresa al cuarto conservando el dibujo.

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
- C: borrar. N: siguiente modelo. Los modelos son uno, dos y tres.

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
Toca BORRAR o SIGUIENTE con la punta para activar los controles del tablero.
En el borde delantero tambien hay botones Fino, Mediano, Grueso y DESHACER.
La escena VR necesita validacion con el visor real; no se ha probado en hardware.

## Validacion y limites
Scripts compilados con las bibliotecas locales de Unity. Dinamica de presion
verificada a 30, 60 y 120 FPS: al levantar, el radio disminuye de 49.75 a 1.49
pixeles con tamano 34. La apariencia y comodidad necesitan prueba en Game.
No hay reconocimiento automatico de kanji ni guardado entre sesiones de Play.

## Equipo
Todos deben usar exactamente Unity 6000.5.10f1 y clonar el mismo repositorio.
Versionar Assets con sus .meta, Packages y ProjectSettings. Excluir Library,
Temp, Logs y UserSettings. Instalar Git LFS antes de descargar recursos grandes.
Coordinar la edicion de escenas para evitar que dos personas cambien la misma.
Antes de entregar, agregar BrushVR a las escenas de compilacion y probar con visor.


La guia de repaso usa los tres modelos disponibles: uno, dos y tres.
La guia se compone aparte de la tinta, por lo que deshacer no la borra.
Borrar el papel o cambiar de modelo limpia el historial de trazos.
