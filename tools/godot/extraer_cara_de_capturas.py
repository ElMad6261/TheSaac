# -*- coding: utf-8 -*-
"""
Saca el atlas de la cara de Isaac (assets/texturas/T_Cara_Isaac.png) a partir de capturas del juego.

Se corrio UNA VEZ, en noviembre de 2026, para pasar la cara de mallas 3D a textura sin que cambiara
nada de como se veia: las caras del atlas son exactamente las que dibujaban las piezas Cara_* de
isaac.blend. De aqui en adelante la cara se edita abriendo el PNG en un editor de pixel art
(Aseprite); este script no hace falta para eso y no hay que volver a correrlo.

Queda en el repo por dos razones: deja constancia de de donde salio el arte, y sirve de receta por si
alguna vez se quiere volver a sacar la cara del modelo 3D (por ejemplo para una expresion nueva que se
modele en Blender).

Como se usa
-----------
1. Correr el juego con la cara vieja (las mallas Cara_* visibles) y una camara ortografica acercada a
   la cabeza, con el mismo angulo que la camara de sala (-65 grados).
2. Capturar cuatro fotos: de frente normal, de frente herido, de perfil normal y de perfil herido.
   Para las de perfil, girar SOLO la cabeza con las flechas, asi Isaac no se mueve.
3. Poner las rutas en CAPTURAS y correr: python tools/godot/extraer_cara_de_capturas.py

Como funciona
-------------
De cada captura se busca la silueta de Isaac por color, se mide la cabeza (la fila mas ancha da el
centro y el radio) y se separa la cara del resto: el contorno negro del cuerpo es UNA sola componente
conexa que recorre cabeza, brazos y piernas, asi que se descarta entera salvo lo que se mete hacia
dentro a la altura de la boca (la boca de perfil, que toca el contorno). Lo que queda se recorta a una
caja de MARGEN radios de cabeza y se reduce a la celda, remuestreando cada color por separado para que
los trazos finos (los dientes) no se pierdan.

El lado izquierdo es el espejo del derecho. La columna de espaldas queda vacia a proposito: se ve la
nuca.
"""
import numpy as np
from PIL import Image
from scipy import ndimage

# Las capturas de las que salio el atlas (ya no estan en el repo; ver "Como se usa").
CAPTURAS = {
    ("frente", "normal"): "capturas/cara_frente_normal.png",
    ("frente", "herido"): "capturas/cara_frente_herido.png",
    ("lado",   "normal"): "capturas/cara_perfil_normal.png",
    ("lado",   "herido"): "capturas/cara_perfil_herido.png",
}
SALIDA = "assets/texturas/T_Cara_Isaac.png"

PIEL   = np.array([230, 195, 188])   # el color de la piel de Isaac en pantalla
CELDA  = 192                         # lado de cada celda del atlas, en pixeles
MARGEN = 1.18                        # la celda cubre 1.18 radios de cabeza desde el centro
NEGRO, AZUL, BLANCO = (0, 0, 0), (90, 190, 230), (255, 255, 255)


def analizar(ruta):
    """Devuelve las mascaras de la cara (negro, azul, blanco) y la cabeza medida."""
    a = np.array(Image.open(ruta).convert("RGB")).astype(int)
    h, w, _ = a.shape
    piel   = np.abs(a - PIEL).sum(2) < 20
    negro  = a.sum(2) < 40
    azul   = (a[:, :, 2] > a[:, :, 0] + 40) & (a[:, :, 2] > 120)
    blanco = np.abs(a - 255).sum(2) < 60

    todo = piel | negro | azul | blanco
    todo[:90, :120] = False                      # tapa el HUD de la esquina
    lab, n = ndimage.label(todo)
    sil = lab == int(np.argmax(ndimage.sum(todo, lab, range(1, n + 1)))) + 1

    anchos = np.array([(np.nonzero(sil[y])[0].max() - np.nonzero(sil[y])[0].min() + 1)
                       if sil[y].any() else 0 for y in range(h)])
    ytop = int(np.argmax(anchos > 0))
    ymax = ytop + int(np.argmax(anchos[ytop:ytop + 430]))
    xs = np.nonzero(sil[ymax])[0]
    R  = (xs.max() - xs.min() + 1) / 2.0
    cx = (xs.min() + xs.max()) / 2.0
    cy = float(ymax)                             # en un elipsoide la fila mas ancha ES el centro

    yy, xx = np.mgrid[0:h, 0:w]
    r2   = ((xx - cx) / R) ** 2 + ((yy - cy) / R) ** 2
    caja = (np.abs(xx - cx) <= MARGEN * R) & (np.abs(yy - cy) <= MARGEN * R)

    lab2, n2 = ndimage.label(negro)
    anillo = lab2 == int(np.argmax(ndimage.sum(negro, lab2, range(1, n2 + 1)))) + 1

    def sueltas(m):
        """Componentes que no son el contorno del cuerpo ni quedan fuera de la cabeza."""
        out = np.zeros_like(m)
        l, k = ndimage.label(m)
        for i in range(1, k + 1):
            comp = l == i
            if comp.sum() < 12 or (comp & anillo).any():
                continue
            yc, xc = ndimage.center_of_mass(comp)
            if ((xc - cx) / R) ** 2 + ((yc - cy) / R) ** 2 > 0.95 ** 2:
                continue                          # brazos y piernas
            out |= comp
        return out

    boca_de_perfil = anillo & (r2 < 0.72) & (np.abs(yy - cy) < 0.55 * R)
    return (sueltas(negro) | boca_de_perfil) & caja, azul & caja, blanco & caja, cx, cy, R


def recorte(m, cx, cy, R, h, w):
    x0, y0 = int(round(cx - MARGEN * R)), int(round(cy - MARGEN * R))
    lado = int(round(2 * MARGEN * R))
    out = np.zeros((lado, lado), bool)
    sx0, sy0 = max(0, x0), max(0, y0)
    sx1, sy1 = min(w, x0 + lado), min(h, y0 + lado)
    out[sy0 - y0:sy0 - y0 + (sy1 - sy0), sx0 - x0:sx0 - x0 + (sx1 - sx0)] = m[sy0:sy1, sx0:sx1]
    return out


def bajar(m, umbral):
    """Reduce una mascara a la celda. El umbral bajo mantiene los trazos de un pixel."""
    im = Image.fromarray((m * 255).astype(np.uint8), "L").resize((CELDA, CELDA), Image.BOX)
    return np.array(im) >= umbral


def celda(mascaras, cx, cy, R, forma):
    h, w = forma
    out = np.zeros((CELDA, CELDA, 4), np.uint8)
    for m, color, umbral in ((mascaras[0], NEGRO, 70), (mascaras[1], AZUL, 70), (mascaras[2], BLANCO, 55)):
        out[bajar(recorte(m, cx, cy, R, h, w), umbral)] = (*color, 255)
    return Image.fromarray(out, "RGBA")


def main():
    celdas = {}
    forma = None
    for clave, ruta in CAPTURAS.items():
        mn, ma, mb, cx, cy, R = analizar(ruta)
        forma = mn.shape
        celdas[clave] = celda((mn, ma, mb), cx, cy, R, forma)
        print("%-20s radio de cabeza %.1f px" % (str(clave), R))

    # columnas: 0 frente, 1 espaldas (vacia), 2 izquierda, 3 derecha ; filas: 0 normal, 1 herido
    atlas = Image.new("RGBA", (CELDA * 4, CELDA * 2), (0, 0, 0, 0))
    for fila, expr in enumerate(("normal", "herido")):
        atlas.paste(celdas[("frente", expr)], (0, fila * CELDA))
        der = celdas[("lado", expr)]
        atlas.paste(der.transpose(Image.FLIP_LEFT_RIGHT), (2 * CELDA, fila * CELDA))
        atlas.paste(der, (3 * CELDA, fila * CELDA))
    atlas.save(SALIDA)
    print("escrito %s (%dx%d)" % (SALIDA, atlas.width, atlas.height))


if __name__ == "__main__":
    main()
