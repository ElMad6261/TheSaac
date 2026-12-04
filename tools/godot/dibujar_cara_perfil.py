"""Dibuja las caras de PERFIL de Isaac (celdas izquierda y derecha del atlas T_Cara_Isaac.png).

Uso: python dibujar_cara_perfil.py atlas_entrada.png atlas_salida.png [captura_cabeza_sin_cara.png]

La celda izquierda (columna 2) se dibuja con formas geométricas en coordenadas de la celda
(192 px, centro de la cabeza ~ (100, 100)); la derecha (columna 3) es su espejo exacto.
Solo se tocan las filas de la expresión normal (fila 0) y, por coherencia, la de herido (fila 1)
recibe el mismo perfil con ojo "<": PlayerController ya no la usa (de perfil no hay pose de daño),
pero así el atlas queda completo y consistente.

Paleta: la misma de la cara de frente (negro, azul lágrima, blanco dientes).
"""
import sys
import numpy as np
from PIL import Image

CELDA = 192
NEGRO = (0, 0, 0, 255)
AZUL = (90, 190, 230, 255)
BLANCO = (255, 255, 255, 255)

yy, xx = np.mgrid[0:CELDA, 0:CELDA] + 0.5


def elipse(cx, cy, a, b, grados=0.0):
    t = np.radians(grados)
    dx, dy = xx - cx, yy - cy
    u = dx * np.cos(t) + dy * np.sin(t)
    v = -dx * np.sin(t) + dy * np.cos(t)
    return (u / a) ** 2 + (v / b) ** 2 <= 1.0


def trazo(puntos, grosor):
    """Trazo grueso por una polilínea (cápsulas entre puntos), grosor variable por punto."""
    m = np.zeros((CELDA, CELDA), bool)
    for (x1, y1, g1), (x2, y2, g2) in zip(puntos, puntos[1:]):
        for t in np.linspace(0, 1, 24):
            x, y, g = x1 + (x2 - x1) * t, y1 + (y2 - y1) * t, (g1 + (g2 - g1) * t) * grosor
            m |= (xx - x) ** 2 + (yy - y) ** 2 <= (g / 2) ** 2
    return m


def perfil(herido=False):
    c = np.zeros((CELDA, CELDA, 4), np.uint8)

    # Ojo: elipse inclinada (la parte de arriba hacia la nuca), del mismo estilo que los de frente
    # pero más angosta, porque de perfil se ve de canto. Antes era un círculo de 50 px: ahora ~26 × 38.
    OJO = (60, 106)
    if not herido:
        c[elipse(*OJO, 14, 20.5, -14)] = NEGRO
    else:
        # "<" de daño, mismo tamaño que el ojo normal.
        m = trazo([(70, 90, 1), (49, 106, 1), (70, 122, 1)], 8)
        c[m] = NEGRO

    # Lágrimas: dos chorritos que bajan del borde inferior del ojo, como en la cara de frente
    # (azul liso, sin contorno, terminados en gota).
    chorro_atras = trazo([(67, 122, 1.0), (70, 131, 1.15), (68, 140, 1.0), (70, 146, 1.2)], 8)
    gota_atras = elipse(70, 149, 5.2, 5.8)
    chorro_frente = trazo([(51, 123, 1.0), (48, 129, 0.9), (49, 133, 1.1)], 7)
    gota_frente = elipse(49, 135, 4.0, 4.6)
    lagrimas = chorro_atras | gota_atras | chorro_frente | gota_frente
    if herido:
        lagrimas = chorro_atras | gota_atras
    c[lagrimas & (c[..., 3] == 0)] = AZUL

    # Boca: no es una raya suelta, es una MUESCA del contorno. Una cuña negra que nace dentro del
    # contorno de la cabeza (que es negro, así que se funden) y entra hacia la cara, abierta como
    # la boca de frente, con los dientes de abajo en blanco.
    if not herido:
        forma = elipse(24, 138, 27, 10.5, 10)
        boca = forma & (xx < 49)
        dientes = forma & ~elipse(25, 135.5, 26, 8.5, 10) & (yy > 140) & (xx > 26) & (xx < 46)
    else:
        forma = elipse(24, 140, 23, 12, 8)
        boca = forma & (xx < 46)
        dientes = forma & ~elipse(24, 142.5, 22, 10.5, 8) & (yy < 135) & (xx > 25) & (xx < 42)
    c[boca] = NEGRO
    c[dientes] = BLANCO
    return c, boca


def main():
    ent, sal = sys.argv[1], sys.argv[2]
    a = np.array(Image.open(ent).convert('RGBA'))
    limite = None
    if len(sys.argv) > 3:
        limite = np.load(sys.argv[3])  # máscara de la celda: True = dentro del contorno exterior
    for fila, herido in ((0, False), (1, True)):
        c, _ = perfil(herido)
        if limite is not None:
            c[~limite] = 0
        y0 = fila * CELDA
        a[y0:y0 + CELDA, 2 * CELDA:3 * CELDA] = c
        a[y0:y0 + CELDA, 3 * CELDA:4 * CELDA] = c[:, ::-1]
    Image.fromarray(a).save(sal, optimize=True)


if __name__ == '__main__':
    main()
