# Deterministic synthetic review attachments. No real people, plates, logos or documents.
import sys, pathlib
from PIL import Image, ImageDraw, ImageFilter
out = pathlib.Path(sys.argv[1])
W, H = 960, 640

def car(draw, ox, oy, s, body, side):
    # Simple generic hatchback silhouette, not any real model.
    if side:
        draw.rounded_rectangle([ox, oy+90*s, ox+520*s, oy+200*s], 28*s, fill=body)
        draw.polygon([(ox+90*s, oy+92*s), (ox+170*s, oy+20*s), (ox+380*s, oy+20*s), (ox+460*s, oy+92*s)], fill=body)
        draw.polygon([(ox+120*s, oy+88*s), (ox+185*s, oy+34*s), (ox+265*s, oy+34*s), (ox+265*s, oy+88*s)], fill=(170, 196, 214))
        draw.polygon([(ox+280*s, oy+88*s), (ox+280*s, oy+34*s), (ox+370*s, oy+34*s), (ox+430*s, oy+88*s)], fill=(170, 196, 214))
        for cx in (ox+120*s, ox+400*s):
            draw.ellipse([cx-52*s, oy+150*s, cx+52*s, oy+254*s], fill=(34, 38, 42))
            draw.ellipse([cx-24*s, oy+178*s, cx+24*s, oy+226*s], fill=(150, 156, 160))
    else:
        draw.rounded_rectangle([ox, oy+80*s, ox+420*s, oy+230*s], 36*s, fill=body)
        draw.polygon([(ox+60*s, oy+82*s), (ox+110*s, oy+10*s), (ox+310*s, oy+10*s), (ox+360*s, oy+82*s)], fill=body)
        draw.polygon([(ox+86*s, oy+78*s), (ox+124*s, oy+24*s), (ox+296*s, oy+24*s), (ox+334*s, oy+78*s)], fill=(170, 196, 214))
        for lx in (ox+30*s, ox+320*s):
            draw.rounded_rectangle([lx, oy+110*s, lx+70*s, oy+140*s], 10*s, fill=(238, 232, 200))
        draw.rounded_rectangle([ox+150*s, oy+170*s, ox+270*s, oy+200*s], 4*s, fill=(245, 245, 245))
        draw.text((ox+166*s, oy+178*s), "TEST 00", fill=(30, 30, 30))

def photo(name, side, body, dent):
    img = Image.new("RGB", (W, H), (205, 208, 204))
    d = ImageDraw.Draw(img)
    for y in range(H):  # sky to pavement
        t = y / H
        d.line([(0, y), (W, y)], fill=(int(196 - 60*t), int(204 - 62*t), int(212 - 70*t)))
    d.rectangle([0, 470, W, H], fill=(92, 96, 98))
    for x in range(0, W, 120):
        d.rectangle([x, 560, x+60, 568], fill=(210, 210, 200))
    car(d, 210 if side else 270, 190, 1.0, body, side)
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    d = ImageDraw.Draw(img)
    x, y, r = dent
    d.ellipse([x-r, y-r, x+r, y+r], outline=(214, 40, 40), width=5)
    d.rectangle([0, 0, W, 34], fill=(20, 24, 28))
    d.text((14, 11), "SYNTHETIC REVIEW PHOTO - NOT A REAL VEHICLE - InsuranceClaims local review only", fill=(255, 214, 102))
    img.save(out / name, "JPEG", quality=72, optimize=True, progressive=True)

photo("damage-front.jpg", False, (40, 92, 140), (395, 330, 52))
photo("damage-side.jpg", True, (156, 160, 166), (520, 330, 60))
photo("damage-rear.jpg", False, (172, 52, 48), (330, 320, 46))

# A form-like scan: lines and boxes, explicitly synthetic, no personal data.
img = Image.new("L", (840, 1188), 250)
d = ImageDraw.Draw(img)
d.rectangle([40, 40, 800, 1148], outline=90, width=3)
d.text((60, 60), "SYNTHETIC DOCUMENT - FOR LOCAL UI REVIEW ONLY - NO LEGAL VALUE", fill=40)
for i, y in enumerate(range(130, 1080, 64)):
    d.text((60, y), f"Field {i+1:02d}", fill=80)
    d.line([(200, y+14), (780, y+14)], fill=170, width=2)
d.rectangle([560, 960, 780, 1100], outline=120, width=2)
d.text((580, 1030), "stamp area (test)", fill=120)
img.save(out / "policy-scan.png", "PNG", optimize=True)

# A one-page PDF receipt built by hand (Helvetica, Latin text only).
text = "BT /F1 18 Tf 72 760 Td (SYNTHETIC PAYMENT RECEIPT - TEST ONLY) Tj 0 -32 Td /F1 12 Tf (Amount: 1250000 IRR   Reference: REVIEW-0001) Tj 0 -20 Td (Not a real transaction. InsuranceClaims local review dataset.) Tj ET"
objs = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
        f"<< /Length {len(text)} >>\nstream\n{text}\nendstream", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"]
pdf, offsets = b"%PDF-1.4\n", []
for i, o in enumerate(objs, 1):
    offsets.append(len(pdf)); pdf += f"{i} 0 obj\n{o}\nendobj\n".encode()
xref = len(pdf)
pdf += f"xref\n0 {len(objs)+1}\n0000000000 65535 f \n".encode() + b"".join(f"{o:010d} 00000 n \n".encode() for o in offsets)
pdf += f"trailer\n<< /Size {len(objs)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode()
(out / "payment-receipt.pdf").write_bytes(pdf)
