import base64, hashlib, json, os, tempfile, time, unittest, uuid
from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import rsa, padding

temp = tempfile.TemporaryDirectory()
os.environ["GOF2_SOCIAL_DB"] = os.path.join(temp.name, "test.sqlite3")
from app import app, connect

def b64(b): return base64.b64encode(b).decode("ascii")
class Player:
    def __init__(self):
        self.key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        self.n = self.key.public_key().public_numbers().n.to_bytes(256, "big")
        self.id = hashlib.sha256(self.n).hexdigest()
    def envelope(self, op="sync", target="", **kw):
        p = dict(op=op, target=target, name="Pilot", nonce=uuid.uuid4().hex, time=int(time.time()), server="")
        p.update(kw)
        raw = json.dumps(p).encode()
        return dict(payload=b64(raw), modulus=b64(self.n), exponent=b64(b"\x01\x00\x01"),
                    signature=b64(self.key.sign(raw,padding.PKCS1v15(),hashes.SHA256())))

class SocialTests(unittest.TestCase):
    def setUp(self):
        with connect() as c:
            for table in ("links","players","nonces"): c.execute("DELETE FROM " + table)
        self.client=app.test_client()
        self.a,self.b=Player(),Player()
        self.send(self.a); self.send(self.b)
    def send(self,p,op="sync",target="",**kw):
        r=self.client.post("/v1/social",json=p.envelope(op,target,**kw))
        self.assertEqual(r.status_code,200)
        return r.get_json()
    def friend(self):
        self.send(self.a,"request",self.b.id)
        self.assertEqual(self.send(self.b)["friends"][0]["state"],"incoming")
        self.send(self.b,"accept",self.a.id)
    def test_mutual_accept_and_remove(self):
        self.friend()
        self.assertEqual(self.send(self.a)["friends"][0]["state"],"friend")
        self.send(self.b,"remove",self.a.id)
        self.assertEqual(self.send(self.a)["friends"],[])
    def test_privacy_and_expiry(self):
        self.friend()
        self.assertEqual(self.send(self.a)["friends"][0]["server"],"")
        self.send(self.b,"privacy",invisible=False,share=True,server="ABC123")
        self.assertEqual(self.send(self.a)["friends"][0]["server"],"ABC123")
        self.send(self.b,"privacy",invisible=True,share=True,server="ABC123")
        p=self.send(self.a)["friends"][0]
        self.assertFalse(p["online"]); self.assertEqual(p["server"],"")
        self.send(self.b,"privacy",invisible=False,share=True,server="ABC123")
        with connect() as c: c.execute("UPDATE players SET seen=0 WHERE id=?",(self.b.id,))
        self.assertFalse(self.send(self.a)["friends"][0]["online"])
    def test_block(self):
        self.friend()
        self.send(self.a,"block",self.b.id)
        self.send(self.b,"request",self.a.id)
        self.assertEqual(self.send(self.b)["friends"],[])
        self.assertEqual(self.send(self.a)["friends"][0]["state"],"blocked")
        self.send(self.a,"unblock",self.b.id)
        self.assertEqual(self.send(self.a)["friends"],[])
    def test_replay_and_tamper(self):
        env=self.a.envelope()
        self.assertEqual(self.client.post("/v1/social",json=env).status_code,200)
        self.assertEqual(self.client.post("/v1/social",json=env).status_code,401)
        env=self.a.envelope()
        env["modulus"]=b64(self.b.n)
        self.assertEqual(self.client.post("/v1/social",json=env).status_code,401)
    def test_unregistered_block(self):
        other=Player()
        self.send(self.a,"block",other.id)
        self.assertEqual(self.send(self.a)["friends"][0]["id"],other.id)
        self.send(other,"request",self.a.id)
        self.assertEqual(self.send(other)["friends"],[])
if __name__ == "__main__": unittest.main()
