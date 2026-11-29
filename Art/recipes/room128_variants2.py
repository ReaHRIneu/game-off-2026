"""방 변형·새 방 그림 9종 — 2026-11-29 아트 다양화(사용자 지시 「방 변형판 추가·새 방 종류 추가·소품 세트 늘리기」).

챕터 1 여섯 스테이지가 구시가지 방 약 14종을 돌려 써서 반복이 눈에 띄었다(복도·창고 7스테이지, 계단실·셋방·상점 5스테이지).
방식은 room128_variants(W-046)와 같다: L1 껍데기·L3 조명(·어둠)은 바탕 방을 그대로 복사하고 L2 소품만 바꾼다.
바탕 L2에서 빛을 내는 소품(전구·TV·간판·모니터·천장 기구)은 남기고, 나머지 영역만 지운 뒤 새 소품을 그린다(엔진 조명 D-151의 빛 위치가 그대로 맞음).
새 방 종류(ot_laundry·ot_office)도 같은 껍데기·조명을 쓰고 소품이 완전히 다른 방으로 만든다.
게임 판정(계단·문·해치·오브젝트 자리)은 바꾸지 않는다. 팔레트는 기존 문자만 쓴다(새 색 없음).
바탕 방 그림이 먼저 있어야 한다(room128_ch1recolor·room128_ch1rooms 먼저).
"""
import json
import shutil

from PIL import Image

from artkit import EXPORT, PIX, canvas, draw_ellipse, draw_line, draw_poly, palette_check, pbox, pfill, pset, save
from pixfont import draw_text
from prop import box3, contact_shadow, dither_fill

W, H = 640, 384
FLOOR, CEIL = 352, 28


def base_props(room):
    return Image.open(EXPORT / f"rooms128/{room}/L2_props.png").convert("RGBA")


def cl(im, x0, y0, x1, y1):
    """영역 지우기(투명)."""
    for y in range(max(0, y0), min(H, y1 + 1)):
        for x in range(max(0, x0), min(W, x1 + 1)):
            im.putpixel((x, y), (0, 0, 0, 0))


# ---------- 공용 소품(소품 세트) ----------

def crate(im, x0, y0, x1, y1, base="D", light="h", dark="d"):
    box3(im, x0, y0, x1, y1, base, light, dark, bevel=3)
    pfill(im, x0 + 3, (y0 + y1) // 2, x1 - 3, (y0 + y1) // 2 + 1, dark)
    pfill(im, (x0 + x1) // 2 - 1, y0 + 3, (x0 + x1) // 2, y1 - 3, dark)


def drum(im, x, w=46, h=70, c="b", lt="C", dk="B"):
    """기름통: 세로 줄무늬 + 테 두 줄."""
    y0 = FLOOR - h
    box3(im, x, y0, x + w, FLOOR - 1, c, lt, dk, bevel=3)
    for ry in (y0 + h // 3, y0 + 2 * h // 3):
        pfill(im, x + 1, ry, x + w - 1, ry + 2, "K")
    pfill(im, x + 8, y0 + 6, x + 10, FLOOR - 8, lt)
    pfill(im, x + w // 2 - 6, y0 + 3, x + w // 2 + 6, y0 + 6, "K")


def washer(im, x, y, w=62, h=74, body="W", trim="U"):
    """세탁기·건조기: 몸체 + 동그란 문 + 버튼 줄."""
    box3(im, x, y, x + w, y + h, body, "W", "U", bevel=3)
    pfill(im, x + 3, y + 3, x + w - 3, y + 12, trim)
    for i in range(3):
        pfill(im, x + 8 + i * 9, y + 6, x + 12 + i * 9, y + 9, "G" if i == 0 else "K")
    cx, cy, r = x + w // 2, y + 12 + (h - 12) // 2, min(w, h - 12) // 2 - 6
    draw_ellipse(im, (cx - r - 3, cy - r - 3, cx + r + 3, cy + r + 3), "K")
    draw_ellipse(im, (cx - r, cy - r, cx + r, cy + r), "H")
    draw_ellipse(im, (cx - r + 5, cy - r + 5, cx + r - 5, cy + r - 5), "b")
    pfill(im, cx - r + 8, cy - 4, cx - r + 10, cy + 4, "C")


def shelf_books(im, x0, y, x1, colors="RbGYCTr"):
    box3(im, x0, y, x1, y + 6, "D", "h", "d", bevel=2)
    x = x0 + 4
    i = 0
    while x < x1 - 8:
        bw, bh = 6 + (i * 3) % 5, 18 + (i * 7) % 10
        c = colors[i % len(colors)]
        pfill(im, x, y - bh, x + bw, y - 1, c); pbox(im, x, y - bh, x + bw, y - 1, "K")
        x += bw + 2
        i += 1


def poster(im, x, y, w, h, bg, fg, accent):
    box3(im, x, y, x + w, y + h, bg, fg, "K", bevel=2)
    pfill(im, x + 5, y + 5, x + w - 5, y + h // 2, accent)
    for ly in range(y + h // 2 + 6, y + h - 4, 7):
        pfill(im, x + 5, ly, x + w - 5 - (ly % 3) * 6, ly + 1, fg)


def plant(im, x, h=60, pot="o"):
    for pts, c in [([(x, FLOOR - 26), (x - 18, FLOOR - h), (x - 8, FLOOR - h - 6), (x + 4, FLOOR - 30)], "g"),
                   ([(x + 4, FLOOR - 26), (x + 10, FLOOR - h - 14), (x + 22, FLOOR - h - 8), (x + 12, FLOOR - 28)], "G"),
                   ([(x + 6, FLOOR - 26), (x + 30, FLOOR - h + 12), (x + 36, FLOOR - h + 20), (x + 12, FLOOR - 24)], "g")]:
        draw_poly(im, pts, c)
    box3(im, x - 12, FLOOR - 26, x + 22, FLOOR - 1, pot, "A", "r", bevel=3)


def chair(im, x, c="R", dk="r"):
    pfill(im, x, FLOOR - 70, x + 4, FLOOR - 1, "K")
    box3(im, x, FLOOR - 70, x + 26, FLOOR - 50, c, "W", dk, bevel=2)
    box3(im, x, FLOOR - 36, x + 30, FLOOR - 30, c, "W", dk, bevel=2)
    pfill(im, x + 26, FLOOR - 30, x + 30, FLOOR - 1, "K")


# ---------- 셋방 변형: 2층 침대·책상과 노트북·기타·포스터(TV·전구는 그대로) ----------

def props_ot_rental_b():
    pr = base_props("ot_rental")
    cl(pr, 0, 40, 280, 351); cl(pr, 306, 40, 545, 351); cl(pr, 280, 170, 306, 351); cl(pr, 545, 40, 640, 246)
    # 2층 침대(왼쪽)
    for (y, c, lt) in [(FLOOR - 52, "b", "C"), (FLOOR - 150, "R", "m")]:
        box3(pr, 24, y, 196, y + 16, "D", "h", "d", bevel=2)
        box3(pr, 30, y - 14, 190, y, c, lt, "K", bevel=2)
        box3(pr, 34, y - 22, 74, y - 8, "W", "W", "U", bevel=2)
    for x in (20, 196):
        pfill(pr, x, FLOOR - 190, x + 6, FLOOR - 1, "d"); pfill(pr, x + 1, FLOOR - 190, x + 2, FLOOR - 1, "h")
    for y in range(FLOOR - 130, FLOOR - 52, 18):
        pfill(pr, 172, y, 196, y + 2, "d")                              # 사다리
    # 포스터 두 장
    poster(pr, 216, 96, 50, 70, "T", "W", "c")
    poster(pr, 330, 104, 40, 56, "i", "W", "R")
    # 책상 + 노트북 + 스탠드 + 의자
    box3(pr, 360, FLOOR - 76, 528, FLOOR - 66, "D", "h", "d", bevel=2)
    pfill(pr, 366, FLOOR - 66, 372, FLOOR - 1, "d"); pfill(pr, 516, FLOOR - 66, 522, FLOOR - 1, "d")
    box3(pr, 470, FLOOR - 66, 516, FLOOR - 20, "d", "D", "K", bevel=2)
    pfill(pr, 488, FLOOR - 48, 498, FLOOR - 45, "h")
    draw_poly(pr, [(398, FLOOR - 78), (446, FLOOR - 78), (452, FLOOR - 112), (404, FLOOR - 112)], "K")
    pfill(pr, 406, FLOOR - 108, 446, FLOOR - 82, "c"); pfill(pr, 410, FLOOR - 104, 430, FLOOR - 100, "W")
    pfill(pr, 394, FLOOR - 80, 452, FLOOR - 77, "U")
    draw_line(pr, [(372, FLOOR - 78), (378, FLOOR - 118), (396, FLOOR - 126)], "K", 3)
    box3(pr, 392, FLOOR - 132, 408, FLOOR - 120, "Y", "W", "y", bevel=2)
    chair(pr, 412, "H", "J")
    # 기타(벽에 기댐)
    draw_ellipse(pr, (232, FLOOR - 70, 272, FLOOR - 24), "o"); draw_ellipse(pr, (238, FLOOR - 96, 266, FLOOR - 60), "o")
    draw_ellipse(pr, (246, FLOOR - 56, 258, FLOOR - 44), "K")
    pfill(pr, 249, FLOOR - 150, 255, FLOOR - 80, "d"); box3(pr, 245, FLOOR - 166, 259, FLOOR - 148, "d", "D", "K", bevel=2)
    # 상자 묶음(오른쪽, TV 왼쪽)
    crate(pr, 544, FLOOR - 40, 572, FLOOR - 1)
    contact_shadow(pr, 20, 200, FLOOR + 1); contact_shadow(pr, 360, 530, FLOOR + 1)
    return pr


# ---------- 상점 변형: 국숫집 — 카운터·의자·메뉴판·김 나는 솥·홍등(간판은 그대로) ----------

def props_ot_shop_b():
    pr = base_props("ot_shop")
    cl(pr, 0, 40, 275, 351); cl(pr, 421, 40, 640, 351); cl(pr, 275, 142, 421, 351); cl(pr, 275, 40, 421, 55)   # 간판(276~420, 56~141)은 남김
    # 홍등 줄
    draw_line(pr, [(10, 60), (150, 78), (290, 66)], "K", 2)
    for x in (40, 110, 180, 250):
        y = 66 + (x % 70) // 6
        pfill(pr, x + 8, y, x + 9, y + 6, "K")
        draw_ellipse(pr, (x, y + 6, x + 18, y + 30), "R"); pfill(pr, x + 3, y + 10, x + 15, y + 11, "r"); pfill(pr, x + 3, y + 24, x + 15, y + 25, "r")
        pfill(pr, x + 6, y + 30, x + 12, y + 33, "Y")
    # 메뉴판
    box3(pr, 30, 112, 190, 190, "d", "D", "K", bevel=3)
    pfill(pr, 38, 120, 182, 182, "K")
    for i, (t, c) in enumerate([("RAMEN", "W"), ("UDON", "W"), ("TEA", "Y")]):
        draw_text(pr, 46, 128 + i * 18, t, c); pfill(pr, 140, 130 + i * 18, 172, 133 + i * 18, "Y")
    # 카운터(앞) + 솥 + 의자 세 개
    box3(pr, 20, FLOOR - 92, 396, FLOOR - 80, "D", "h", "d", bevel=2)
    box3(pr, 26, FLOOR - 80, 390, FLOOR - 1, "d", "D", "K", bevel=2)
    for x in range(40, 380, 48):
        pfill(pr, x, FLOOR - 70, x + 30, FLOOR - 66, "D")
    box3(pr, 220, FLOOR - 128, 290, FLOOR - 92, "U", "W", "H", bevel=3)                # 솥
    pfill(pr, 216, FLOOR - 132, 294, FLOOR - 126, "K")
    for (x, y) in [(236, FLOOR - 150), (252, FLOOR - 164), (268, FLOOR - 146), (246, FLOOR - 180)]:   # 김
        draw_ellipse(pr, (x, y, x + 12, y + 10), "W", 2)
    for x in (60, 140):                                                                   # 그릇
        draw_ellipse(pr, (x, FLOOR - 104, x + 28, FLOOR - 90), "W"); pfill(pr, x + 2, FLOOR - 98, x + 26, FLOOR - 93, "r")
    for x in (420, 486, 552):
        pfill(pr, x + 12, FLOOR - 40, x + 16, FLOOR - 1, "K")
        draw_ellipse(pr, (x, FLOOR - 50, x + 28, FLOOR - 38), "R"); pfill(pr, x + 2, FLOOR - 44, x + 26, FLOOR - 40, "r")
    contact_shadow(pr, 20, 396, FLOOR + 1)
    return pr


# ---------- 빈 점포 변형: 공사 중 — 덮개 씌운 가구·사다리·페인트 통·비닐막·임대 표지(형광등은 그대로) ----------

def props_ot_vacant_b():
    pr = base_props("ot_vacant")
    cl(pr, 0, 84, 640, 351); cl(pr, 230, 30, 640, 84)
    # 덮개 씌운 가구(둥근 천)
    for (x0, x1, top, c, dk) in [(24, 150, FLOOR - 96, "U", "H"), (160, 250, FLOOR - 64, "W", "U")]:
        draw_poly(pr, [(x0, FLOOR - 1), (x0 + 10, top + 10), (x0 + 30, top), (x1 - 30, top), (x1 - 10, top + 10), (x1, FLOOR - 1)], c)
        for fx in range(x0 + 22, x1 - 10, 24):
            draw_line(pr, [(fx, top + 6), (fx - 6, FLOOR - 2)], dk, 2)
        pfill(pr, x0, FLOOR - 6, x1, FLOOR - 1, dk)
    # A자 사다리
    draw_line(pr, [(286, FLOOR - 1), (318, FLOOR - 170)], "Y", 6); draw_line(pr, [(352, FLOOR - 1), (320, FLOOR - 170)], "y", 6)
    for y in range(FLOOR - 140, FLOOR - 10, 32):
        t = (FLOOR - y) / 170
        pfill(pr, int(286 + 32 * t) + 2, y, int(352 - 32 * t) - 2, y + 3, "Y")
    # 페인트 통 + 롤러
    for (x, c) in [(368, "b"), (406, "W")]:
        box3(pr, x, FLOOR - 34, x + 30, FLOOR - 1, "U", "W", "H", bevel=2); pfill(pr, x + 2, FLOOR - 26, x + 28, FLOOR - 16, c)
        draw_ellipse(pr, (x + 2, FLOOR - 42, x + 28, FLOOR - 30), "K", 2)
    draw_line(pr, [(448, FLOOR - 4), (470, FLOOR - 48)], "K", 3); box3(pr, 462, FLOOR - 58, 494, FLOOR - 46, "W", "W", "U", bevel=2)
    # 비닐막(창 왼쪽, 늘어짐) — 창(404~596)은 비워 둠
    for x in range(250, 396, 6):
        pfill(pr, x, 96 + (x % 18), x + 1, 290 - (x % 30), "C" if x % 12 else "c")
    pfill(pr, 248, 92, 398, 96, "U")
    # 임대 표지(창 아래 벽)
    box3(pr, 440, 330, 560, 350, "W", "W", "U", bevel=2); draw_text(pr, 462, 336, "FOR RENT", "R")
    contact_shadow(pr, 20, 260, FLOOR + 1); contact_shadow(pr, 280, 500, FLOOR + 1)
    return pr


# ---------- 창고 변형 b: 기름통·팔레트 위 자루·체인 호이스트·바퀴 사다리(전구는 그대로) ----------

def props_ot_storage_b():
    pr = base_props("ot_storage")
    cl(pr, 0, 40, 295, 351); cl(pr, 345, 40, 640, 351); cl(pr, 295, 156, 345, 351)
    # 체인 호이스트(왼쪽 위 레일)
    pfill(pr, 10, 60, 290, 66, "U"); pfill(pr, 10, 66, 290, 67, "K")
    for y in range(68, 200, 8):
        draw_ellipse(pr, (140, y, 148, y + 9), "U", 2)
    box3(pr, 130, 200, 158, 224, "Y", "W", "y", bevel=2); draw_line(pr, [(144, 224), (144, 236), (136, 242)], "K", 4)
    # 기름통 세 개
    drum(pr, 24, c="b", lt="C", dk="B"); drum(pr, 74, c="r", lt="R", dk="E"); drum(pr, 40, w=40, h=56, c="g", lt="G", dk="E")
    # 팔레트 + 자루 더미
    box3(pr, 380, FLOOR - 14, 560, FLOOR - 1, "D", "h", "d", bevel=2)
    for x in range(392, 556, 40):
        pfill(pr, x, FLOOR - 8, x + 18, FLOOR - 4, "K")
    for (x, y, w) in [(386, FLOOR - 48, 60), (444, FLOOR - 50, 60), (500, FLOOR - 46, 58), (414, FLOOR - 82, 60), (472, FLOOR - 84, 58), (444, FLOOR - 114, 56)]:
        draw_ellipse(pr, (x, y, x + w, y + 36), "x"); draw_ellipse(pr, (x + 4, y + 4, x + w - 4, y + 32), "x")
        pfill(pr, x + 14, y + 14, x + w - 14, y + 17, "z"); pbox(pr, x + 2, y + 2, x + w - 2, y + 34, "K") if False else None
        draw_ellipse(pr, (x, y, x + w, y + 36), "K", 2)
    # 바퀴 사다리(오른쪽)
    for x in (584, 624):
        pfill(pr, x, 120, x + 4, FLOOR - 10, "U")
    for y in range(136, FLOOR - 16, 26):
        pfill(pr, 584, y, 628, y + 3, "U")
    for x in (580, 620):
        draw_ellipse(pr, (x, FLOOR - 12, x + 12, FLOOR), "K")
    contact_shadow(pr, 20, 130, FLOOR + 1); contact_shadow(pr, 380, 630, FLOOR + 1)
    return pr


# ---------- 창고 변형 c: 사물함 줄·공구 걸이판·작업대와 바이스(전구는 그대로) ----------

def props_ot_storage_c():
    pr = base_props("ot_storage")
    cl(pr, 0, 40, 295, 351); cl(pr, 345, 40, 640, 351); cl(pr, 295, 156, 345, 351)
    # 사물함 다섯 칸
    for i in range(5):
        x = 20 + i * 52
        box3(pr, x, 130, x + 48, FLOOR - 1, "T" if i % 2 else "t", "c", "K", bevel=2)
        for vy in range(144, 168, 6):
            pfill(pr, x + 10, vy, x + 38, vy + 1, "K")
        pfill(pr, x + 38, 220, x + 42, 240, "U")
        box3(pr, x + 12, 176, x + 36, 190, "W", "W", "U", bevel=2)
    # 공구 걸이판
    box3(pr, 370, 96, 610, 210, "d", "D", "K", bevel=3)
    for y in range(106, 204, 10):
        for x in range(380, 604, 10):
            pset(pr, x, y, "K")
    draw_line(pr, [(392, 110), (392, 170)], "U", 5); box3(pr, 384, 104, 400, 118, "R", "W", "r", bevel=2)       # 망치
    draw_line(pr, [(430, 110), (452, 180)], "U", 4); draw_line(pr, [(452, 110), (430, 180)], "U", 4)        # 가위
    draw_ellipse(pr, (480, 114, 530, 164), "Y", 5)                                                        # 줄 감개
    for x in range(548, 600, 12):
        pfill(pr, x, 112, x + 4, 112 + (x - 540), "U"); pfill(pr, x, 112, x + 4, 118, "R")                  # 드라이버
    # 작업대 + 바이스 + 상자
    box3(pr, 360, FLOOR - 82, 620, FLOOR - 70, "D", "h", "d", bevel=2)
    for x in (368, 600):
        pfill(pr, x, FLOOR - 70, x + 8, FLOOR - 1, "d")
    pfill(pr, 368, FLOOR - 24, 608, FLOOR - 20, "d")
    box3(pr, 380, FLOOR - 104, 420, FLOOR - 82, "U", "W", "H", bevel=2); pfill(pr, 420, FLOOR - 98, 438, FLOOR - 94, "U")
    crate(pr, 520, FLOOR - 112, 580, FLOOR - 82, "r", "R", "E")
    crate(pr, 470, FLOOR - 66, 530, FLOOR - 26)
    contact_shadow(pr, 20, 280, FLOOR + 1); contact_shadow(pr, 360, 620, FLOOR + 1)
    return pr


# ---------- 로비 변형: 우편함 벽·긴 의자·우산꽂이·게시판·야자 화분(천장 기구·안내 데스크 모니터는 그대로) ----------

def props_ot_lobby_b():
    pr = base_props("ot_lobby")
    cl(pr, 0, 90, 408, 351); cl(pr, 602, 90, 640, 351)
    # 우편함 벽(왼쪽, 창 오른쪽)
    box3(pr, 180, 110, 392, 220, "U", "W", "H")
    for r in range(3):
        for c in range(6):
            x, y = 186 + c * 34, 116 + r * 34
            box3(pr, x, y, x + 30, y + 30, "d" if (r + c) % 3 == 0 else "H", "U", "K", bevel=2)
            pfill(pr, x + 6, y + 6, x + 24, y + 10, "W"); pfill(pr, x + 13, y + 20, x + 17, y + 23, "K")
    # 긴 의자
    box3(pr, 186, FLOOR - 46, 380, FLOOR - 38, "D", "h", "d", bevel=2)
    box3(pr, 186, FLOOR - 76, 380, FLOOR - 66, "D", "h", "d", bevel=2)
    for x in (194, 366):
        pfill(pr, x, FLOOR - 66, x + 6, FLOOR - 1, "K")
    # 우산꽂이 + 우산
    box3(pr, 20, FLOOR - 40, 52, FLOOR - 1, "U", "W", "H", bevel=2)
    for (x, c) in [(26, "R"), (36, "b"), (44, "Y")]:
        draw_line(pr, [(x, FLOOR - 38), (x - 2, FLOOR - 92)], c, 4); pfill(pr, x - 6, FLOOR - 96, x, FLOOR - 92, "K")
    # 게시판(창 위쪽이 아닌 오른쪽 벽)
    box3(pr, 604, 120, 636, 200, "d", "D", "K", bevel=2)
    for (y, c) in [(126, "W"), (150, "Y"), (172, "C")]:
        pfill(pr, 608, y, 630, y + 18, c)
    plant(pr, 140, 80)
    contact_shadow(pr, 18, 60, FLOOR + 1); contact_shadow(pr, 120, 384, FLOOR + 1)
    return pr


# ---------- 복도 변형 c: 전기 계량기 함·소화전 함·쌓인 의자·파란 물통(형광등 기구는 그대로) ----------

def props_ot_corridor_c():
    pr = base_props("ot_corridor")
    cl(pr, 0, 84, 640, 351)
    # 전기 계량기 함(벽, 왼쪽)
    box3(pr, 26, 100, 190, 196, "U", "W", "H", bevel=3)
    for i in range(4):
        x = 34 + i * 38
        box3(pr, x, 110, x + 32, 150, "K", "H", "K", bevel=2)
        draw_ellipse(pr, (x + 6, 116, x + 26, 136), "W"); pfill(pr, x + 15, 120, x + 17, 128, "R")
        pfill(pr, x + 6, 140, x + 26, 144, "G")
    for x in range(50, 180, 30):
        draw_line(pr, [(x, 196), (x + 4, 236), (x - 6, 300)], "K", 3)
    # 소화전 함
    box3(pr, 250, 130, 330, 250, "r", "R", "K", bevel=3)
    pfill(pr, 258, 138, 322, 200, "K"); draw_ellipse(pr, (266, 146, 314, 194), "R", 6)
    draw_text(pr, 266, 212, "FIRE", "W")
    # 쌓인 의자(오른쪽)
    for i in range(4):
        y = FLOOR - 70 - i * 8
        box3(pr, 470 + i * 2, y, 540 + i * 2, y + 6, "b", "C", "B", bevel=2)
    for x in (472, 534):
        pfill(pr, x, FLOOR - 64, x + 4, FLOOR - 1, "U")
    box3(pr, 472, FLOOR - 120, 540, FLOOR - 98, "b", "C", "B", bevel=2)
    # 파란 물통 두 개
    for x in (566, 604):
        box3(pr, x, FLOOR - 46, x + 30, FLOOR - 1, "b", "C", "B", bevel=3); pfill(pr, x + 10, FLOOR - 52, x + 20, FLOOR - 46, "B")
    contact_shadow(pr, 460, 636, FLOOR + 1)
    return pr


# ---------- 새 방: 코인 세탁소(바탕 껍데기 ot_corridor) ----------

def props_ot_laundry():
    pr = base_props("ot_corridor")
    cl(pr, 0, 84, 640, 351)
    # 간판 띠
    box3(pr, 20, 90, 300, 118, "T", "c", "t", bevel=2); draw_text(pr, 40, 100, "COIN LAUNDRY 24H", "W")
    # 세탁기 4대(아래)·건조기 3대(위, 쌓기)
    for i in range(4):
        washer(pr, 20 + i * 70, FLOOR - 76)
    for i in range(3):
        washer(pr, 55 + i * 70, FLOOR - 152, h=70, trim="H")
    # 접는 탁자 + 빨래 바구니
    box3(pr, 330, FLOOR - 70, 470, FLOOR - 60, "U", "W", "H", bevel=2)
    for x in (338, 456):
        pfill(pr, x, FLOOR - 60, x + 6, FLOOR - 1, "K")
    for (x, c, lt) in [(346, "R", "m"), (380, "b", "C"), (412, "Y", "W")]:
        box3(pr, x, FLOOR - 82, x + 28, FLOOR - 70, c, lt, "K", bevel=2)
    box3(pr, 490, FLOOR - 50, 556, FLOOR - 1, "W", "W", "U", bevel=3)
    for x in range(496, 552, 8):
        pfill(pr, x, FLOOR - 44, x + 2, FLOOR - 8, "U")
    draw_ellipse(pr, (494, FLOOR - 62, 552, FLOOR - 44), "C"); draw_ellipse(pr, (506, FLOOR - 66, 540, FLOOR - 52), "m")
    # 동전 교환기
    box3(pr, 580, FLOOR - 160, 626, FLOOR - 1, "U", "W", "H", bevel=3)
    pfill(pr, 588, FLOOR - 150, 618, FLOOR - 128, "K"); draw_text(pr, 590, FLOOR - 144, "100", "G")
    pfill(pr, 598, FLOOR - 110, 608, FLOOR - 106, "K"); pfill(pr, 590, FLOOR - 60, 616, FLOOR - 44, "K")
    contact_shadow(pr, 20, 300, FLOOR + 1); contact_shadow(pr, 330, 626, FLOOR + 1)
    return pr


# ---------- 새 방: 작은 사무실(바탕 껍데기 ot_lobby — 안내 데스크 자리를 사무 책상으로) ----------

def props_ot_office():
    pr = base_props("ot_lobby")
    cl(pr, 0, 90, 408, 351); cl(pr, 602, 90, 640, 351)
    # 화이트보드
    box3(pr, 186, 100, 390, 196, "U", "W", "H", bevel=3); pfill(pr, 194, 108, 382, 188, "W")
    draw_line(pr, [(206, 170), (240, 140), (276, 156), (316, 120), (360, 132)], "b", 3)
    for (x, y, c) in [(210, 116, "R"), (300, 176, "G")]:
        pfill(pr, x, y, x + 40, y + 3, c)
    pfill(pr, 194, 190, 382, 194, "H")
    # 서류 캐비닛 두 개
    for x in (186, 240):
        box3(pr, x, FLOOR - 112, x + 48, FLOOR - 1, "U", "W", "H", bevel=2)
        for y in range(FLOOR - 104, FLOOR - 8, 26):
            box3(pr, x + 5, y, x + 43, y + 22, "U", "W", "H", bevel=2); pfill(pr, x + 18, y + 9, x + 30, y + 12, "K")
    box3(pr, 196, FLOOR - 128, 226, FLOOR - 112, "W", "W", "U", bevel=2)          # 서류 더미
    # 정수기
    box3(pr, 306, FLOOR - 90, 340, FLOOR - 1, "W", "W", "U", bevel=2)
    draw_ellipse(pr, (304, FLOOR - 140, 342, FLOOR - 88), "C"); draw_ellipse(pr, (310, FLOOR - 132, 336, FLOOR - 96), "b", 2)
    pfill(pr, 312, FLOOR - 70, 318, FLOOR - 64, "R"); pfill(pr, 328, FLOOR - 70, 334, FLOOR - 64, "b")
    # 의자·화분
    chair(pr, 360, "b", "B")
    plant(pr, 140, 70)
    # 벽 시계(오른쪽 벽)
    draw_ellipse(pr, (606, 120, 634, 148), "K"); draw_ellipse(pr, (609, 123, 631, 145), "W")
    draw_line(pr, [(620, 134), (620, 127)], "K", 2); draw_line(pr, [(620, 134), (626, 136)], "K", 2)
    contact_shadow(pr, 120, 400, FLOOR + 1)
    return pr


JOBS = [
    # (새 키, 바탕 방, 소품 함수)
    ("ot_rental_b", "ot_rental", props_ot_rental_b),
    ("ot_shop_b", "ot_shop", props_ot_shop_b),
    ("ot_vacant_b", "ot_vacant", props_ot_vacant_b),
    ("ot_storage_b", "ot_storage", props_ot_storage_b),
    ("ot_storage_c", "ot_storage", props_ot_storage_c),
    ("ot_lobby_b", "ot_lobby", props_ot_lobby_b),
    ("ot_corridor_c", "ot_corridor", props_ot_corridor_c),
    ("ot_laundry", "ot_corridor", props_ot_laundry),
    ("ot_office", "ot_lobby", props_ot_office),
]


def build():
    made = []
    man = json.loads((EXPORT / "manifest.json").read_text(encoding="utf-8"))
    for key, base, fn in JOBS:
        pr = fn()
        assert not palette_check(pr), key
        out = EXPORT / f"rooms128/{key}"
        out.mkdir(parents=True, exist_ok=True)
        for p in sorted((EXPORT / f"rooms128/{base}").glob("L*.png")):
            if p.stem == "L2_props":
                continue
            shutil.copyfile(p, out / p.name)                              # L1 껍데기·L3 조명·어둠은 바탕 그대로
            meta = dict(man.get(f"rooms128/{base}/{p.name}", {}))
            meta["variant_of"] = base
            made.append(save(Image.open(out / p.name).convert("RGBA"), f"rooms128/{key}/{p.name}", meta))
        meta = {"status": "시안", "layer": "L2", "size": [W, H], "floor_y": FLOOR, "variant_of": base}
        made.append(save(pr, f"rooms128/{key}/L2_props.png", meta))

    def comp(k):
        c = Image.open(EXPORT / f"rooms128/{k}/L1_shell.png").convert("RGBA")
        c.alpha_composite(Image.open(EXPORT / f"rooms128/{k}/L2_props.png").convert("RGBA"))
        for p in sorted((EXPORT / f"rooms128/{k}").glob("L3_light_*.png")):
            c.alpha_composite(Image.open(p).convert("RGBA"))
        return c.resize((W // 2, H // 2), Image.NEAREST)

    keys = [k for k, _, _ in JOBS]
    pv = canvas(W // 2 * 3 + 8, H // 2 * 3 + 8, PIX["a"])
    for i, k in enumerate(keys):
        pv.alpha_composite(comp(k), ((i % 3) * (W // 2 + 4), (i // 3) * (H // 2 + 4)))
    made.append(save(pv, "preview/variants_20261129.png", {"status": "미리보기"}))
    return made
