"""D-151: 방 그림의 빛 레이어(L3_light_*.png)에서 엔진 조명용 빛 데이터를 뽑는다.

빛 그림 한 장 = 빛 하나. 모양은 두 가지로 나눈다.
- cone(원뿔): 천장 근처에서 시작해 아래로 퍼지는 빛(천장등·형광등·전구). 꼭짓점 = 맨 위 줄 가운데, 아래 반폭 = 범위 폭/2.
- radial(타원): 그 밖(간판·경고등·화면·벽등). 가운데 = 범위 가운데, 반지름 = 범위 폭/2·높이/2.
색은 빛 점 중 「가장 밝은 자주 쓰인 색」(점의 15% 이상인 색 가운데 밝기 최대)이다. 세기는 점 밀도로 0.6~1.0.
좌표는 방 그림 픽셀(640x384, RT px와 같음) 기준이다.

출력: Art/Export/rooms128/lights.json, 같은 내용을 Unity/Assets/_Project/Resources/room_lights.json에 복사.
실행: python -I tools/art/extract_lights.py
"""
import json
import os
import sys

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ROOMS = os.path.join(ROOT, 'Art', 'Export', 'rooms128')
OUT = os.path.join(ROOMS, 'lights.json')
UNITY_OUT = os.path.join(ROOT, 'Unity', 'Assets', '_Project', 'Resources', 'room_lights.json')
CONE_TOP_MAX = 72        # 꼭짓점이 이 y 위쪽(천장 28 + 여유)이면 원뿔 후보
CONE_ASPECT_MIN = 0.85   # 높이 / 폭이 이 값 이상이면 원뿔


def lum(c):
    return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]


def analyse(path):
    im = Image.open(path).convert('RGBA')
    alpha = im.split()[3].point(lambda a: 255 if a else 0)
    bb = alpha.getbbox()
    if not bb:
        return None
    x0, y0, x1, y1 = bb
    w, h = x1 - x0, y1 - y0
    n = alpha.histogram()[255]
    cols = [(cnt, c[:3]) for cnt, c in im.getcolors(1 << 22) if c[3] > 0]
    total = sum(cnt for cnt, _ in cols)
    major = [c for cnt, c in cols if cnt >= 0.15 * total] or [max(cols)[1]]
    col = max(major, key=lum)
    inten = max(0.6, min(1.0, (n / float(w * h)) / 0.04))
    if y0 <= CONE_TOP_MAX and h >= CONE_ASPECT_MIN * w:
        # 꼭짓점: 맨 위 4줄의 불투명 점 가운데 x
        px = alpha.load()
        xs = [x for y in range(y0, min(y1, y0 + 4)) for x in range(x0, x1) if px[x, y]]
        ax = sum(xs) / len(xs) if xs else (x0 + x1) / 2.0
        return {'type': 'cone', 'x': round(ax, 1), 'y': y0, 'len': h, 'half': round(w / 2.0, 1),
                'col': list(col), 'i': round(inten, 2)}
    return {'type': 'radial', 'x': round((x0 + x1) / 2.0, 1), 'y': round((y0 + y1) / 2.0, 1),
            'rx': round(w / 2.0, 1), 'ry': round(h / 2.0, 1), 'col': list(col), 'i': round(inten, 2)}


def main():
    data = {'note': 'D-151 엔진 조명 데이터(tools/art/extract_lights.py가 L3_light 그림에서 자동 생성). 좌표 = 방 그림 px(640x384)',
            'rooms': {}}
    count = 0
    for room in sorted(os.listdir(ROOMS)):
        d = os.path.join(ROOMS, room)
        if not os.path.isdir(d) or room == 'common':
            continue
        lights = {}
        for f in sorted(os.listdir(d)):
            if not (f.startswith('L3_light_') and f.endswith('.png')):
                continue
            name = f[len('L3_light_'):-4]
            a = analyse(os.path.join(d, f))
            if a:
                lights[name] = a
                count += 1
        if lights:
            data['rooms'][room] = lights
    text = json.dumps(data, ensure_ascii=False, indent=1)
    with open(OUT, 'w', encoding='utf-8') as fp:
        fp.write(text)
    os.makedirs(os.path.dirname(UNITY_OUT), exist_ok=True)
    with open(UNITY_OUT, 'w', encoding='utf-8') as fp:
        fp.write(text)
    cones = sum(1 for r in data['rooms'].values() for l in r.values() if l['type'] == 'cone')
    print('rooms', len(data['rooms']), 'lights', count, 'cone', cones, 'radial', count - cones)
    return 0


if __name__ == '__main__':
    sys.exit(main())
