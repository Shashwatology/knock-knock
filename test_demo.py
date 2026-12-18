import unittest
from demo import Pass

viewer = ("Ravi", "Phone")


class TestPass(unittest.TestCase):
    def setUp(self):
        self.p = Pass()
        self.assertTrue(self.p.redeem(*viewer))
        self.assertTrue(self.p.connect(*viewer))

    def test_reuse_invite(self):
        self.assertFalse(self.p.redeem(*viewer))

    def test_wrong_identity(self):
        self.assertFalse(self.p.connect("Other", "Phone"))
        self.assertFalse(self.p.connect("Ravi", "Tablet"))

    def test_reboot_and_expiry(self):
        self.p.power(False)
        self.assertFalse(self.p.connect(*viewer))
        self.p.advance(23)
        self.p.power(True)
        self.assertFalse(self.p.connected)
        self.assertTrue(self.p.connect(*viewer))
        self.p.advance(24)
        self.assertFalse(self.p.connected)
        self.assertFalse(self.p.connect(*viewer))

    def test_48_hours(self):
        p = Pass(48)
        p.redeem(*viewer)
        p.advance(47)
        self.assertTrue(p.connect(*viewer))
        p.advance(48)
        self.assertFalse(p.connected)

    def test_revoke_offline(self):
        self.p.power(False)
        self.p.revoke()
        self.p.power(True)
        self.assertFalse(self.p.connect(*viewer))

    def test_revoke_live(self):
        self.p.revoke()
        self.assertFalse(self.p.connected)
        self.assertFalse(self.p.connect(*viewer))

    def test_stop(self):
        self.p.stop()
        self.p.power(True)
        self.assertFalse(self.p.enabled)
        self.assertFalse(self.p.connect(*viewer))

    def test_rollback(self):
        self.p.advance(24)
        with self.assertRaises(ValueError):
            self.p.advance(2)
