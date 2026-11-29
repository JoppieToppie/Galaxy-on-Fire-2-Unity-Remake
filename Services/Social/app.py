"""Native GoF2 social service. Run behind HTTPS; one shared SQLite database."""
import os, sqlite3, time, hashlib, base64, json, re
from flask import Flask, request, jsonify
from cryptography.hazmat.primitives.asymmetric import rsa, padding
from cryptography.hazmat.primitives import hashes

app = Flask(__name__)
app.config["MAX_CONTENT_LENGTH"] = 8192
DB = os.environ.get("GOF2_SOCIAL_DB", "social.sqlite3")
def connect():
    c = sqlite3.connect(DB, timeout=10)
    c.row_factory = sqlite3.Row
    return c
with connect() as c:
    c.executescript("""
    CREATE TABLE IF NOT EXISTS players(id TEXT PRIMARY KEY, name TEXT NOT NULL, invisible INTEGER NOT NULL DEFAULT 0, share INTEGER NOT NULL DEFAULT 0, seen INTEGER NOT NULL DEFAULT 0, server TEXT NOT NULL DEFAULT '');
    CREATE TABLE IF NOT EXISTS links(src TEXT, dst TEXT, state TEXT NOT NULL, PRIMARY KEY(src,dst));
    CREATE TABLE IF NOT EXISTS nonces(id TEXT, nonce TEXT, expires INTEGER, PRIMARY KEY(id,nonce));
    CREATE INDEX IF NOT EXISTS links_dst ON links(dst);
    CREATE INDEX IF NOT EXISTS nonces_expiry ON nonces(expires);
    """)
def decode(s):
    return base64.b64decode(s, validate=True)
def fail(code=400):
    return jsonify(error="Request unavailable"), code
@app.post("/v1/social")
def social():
    try:
        envelope = request.get_json()
        raw = decode(envelope["payload"])
        p = json.loads(raw)
        n, e = decode(envelope["modulus"]), decode(envelope["exponent"])
        if len(n) != 256 or e != b"\x01\x00\x01": return fail()
        identity = hashlib.sha256(n).hexdigest()
        key = rsa.RSAPublicNumbers(int.from_bytes(e,"big"),int.from_bytes(n,"big")).public_key()
        key.verify(decode(envelope["signature"]), raw, padding.PKCS1v15(), hashes.SHA256())
        now = int(time.time())
        nonce = p["nonce"]
        if type(p["time"]) is not int or abs(now-p["time"]) > 60 or not re.fullmatch(r"[0-9a-f]{32}",nonce): return fail(401)
        op = p["op"]
        target = p.get("target","")
        if op not in ("sync","request","accept","remove","block","unblock","privacy"): return fail()
        if op in ("request","accept","remove","block","unblock") and (not re.fullmatch(r"[0-9a-f]{64}",target) or target == identity): return fail()
        name = p.get("name","Pilot")
        if not isinstance(name,str) or len(name)>48: return fail()
        server = p.get("server","")
        if not isinstance(server,str) or not re.fullmatch(r"[A-Za-z0-9]{0,12}",server): return fail()
        if op=="privacy" and (type(p.get("invisible")) is not bool or type(p.get("share")) is not bool): return fail()
    except Exception:
        return fail(401)
    with connect() as c:
        c.execute("BEGIN IMMEDIATE")
        c.execute("DELETE FROM nonces WHERE expires < ?", (now,))
        if c.execute("SELECT count(*) FROM nonces WHERE id=?", (identity,)).fetchone()[0]>=30: return fail(429)
        try: c.execute("INSERT INTO nonces VALUES(?,?,?)",(identity,nonce,now+120))
        except sqlite3.IntegrityError: return fail(401)
        c.execute("INSERT OR IGNORE INTO players(id,name) VALUES(?,?)",(identity,name))
        c.execute("UPDATE players SET name=?,seen=?,server=CASE WHEN share=1 AND invisible=0 THEN ? ELSE '' END WHERE id=?",(name,now,server,identity))
        if op=="privacy":
            c.execute("UPDATE players SET invisible=?,share=?,server=? WHERE id=?",(int(p["invisible"]),int(p["share"]),server if p["share"] and not p["invisible"] else "",identity))
        if op in ("request","accept","remove","block","unblock"):
            a,b=identity,target
            def state(x,y):
                row=c.execute("SELECT state FROM links WHERE src=? AND dst=?",(x,y)).fetchone()
                return row[0] if row else None
            def put(x,y,s):
                c.execute("INSERT OR REPLACE INTO links VALUES(?,?,?)",(x,y,s))
            def delete(x,y):
                c.execute("DELETE FROM links WHERE src=? AND dst=? AND state!='blocked'",(x,y))
            own,other=state(a,b),state(b,a)
            if op=="block":
                if own is not None or c.execute("SELECT count(*) FROM links WHERE src=?",(a,)).fetchone()[0]<200:
                    delete(b,a); put(a,b,"blocked")
            elif op=="unblock":
                c.execute("DELETE FROM links WHERE src=? AND dst=? AND state='blocked'",(a,b))
            elif op=="remove":
                delete(a,b); delete(b,a)
            elif own!="blocked" and other!="blocked":
                if op=="request" and own is None and other is None and c.execute("SELECT 1 FROM players WHERE id=?",(b,)).fetchone():
                    if c.execute("SELECT count(*) FROM links WHERE src=? OR dst=?",(a,a)).fetchone()[0]<200 and c.execute("SELECT count(*) FROM links WHERE src=? OR dst=?",(b,b)).fetchone()[0]<200:
                        put(a,b,"pending")
                elif op=="accept" and other=="pending" and own is None:
                    put(a,b,"friend"); put(b,a,"friend")
        me=c.execute("SELECT invisible,share FROM players WHERE id=?",(identity,)).fetchone()
        rows=[]
        for r in c.execute("""SELECT p.*, l.state, l.src, CASE WHEN l.src=? THEN l.dst ELSE l.src END AS peer FROM links l LEFT JOIN players p ON p.id=CASE WHEN l.src=? THEN l.dst ELSE l.src END WHERE (l.src=? OR l.dst=?) AND (l.state='pending' OR l.src=?)""",(identity,identity,identity,identity,identity)):
            state=r["state"]
            online=state=="friend" and not r["invisible"] and now-r["seen"]<90
            rows.append(dict(id=r["peer"],name=r["name"] or r["peer"][:12],state=("incoming" if r["src"]!=identity else "outgoing") if state=="pending" else state,online=bool(online),server=r["server"] if online and r["share"] else ""))
        return jsonify(id=identity,invisible=bool(me["invisible"]),share=bool(me["share"]),friends=rows)
