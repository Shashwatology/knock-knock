"""Offline policy illustration. Hours since Monday 10 AM, no real identity checks."""
from dataclasses import dataclass


@dataclass
class Pass:
    hours: int = 24
    paired: bool = False
    revoked: bool = False
    enabled: bool = True
    online: bool = True
    connected: bool = False
    now: int = 0

    def advance(self, hour):
        if hour < self.now:
            raise ValueError("Clock rollback")
        self.now = hour
        if hour >= self.hours:
            self.connected = False

    def redeem(self, user, device):
        if (self.paired or self.revoked or self.now >= self.hours
                or (user, device) != ("Ravi", "Phone")):
            return False
        self.paired = True
        return True

    def connect(self, user, device):
        allowed = (self.paired and self.enabled and self.online
                   and not self.revoked and self.now < self.hours
                   and (user, device) == ("Ravi", "Phone"))
        if allowed:
            self.connected = True
        return allowed

    def power(self, ready):
        self.online = ready
        self.connected = False

    def revoke(self):
        self.revoked = True
        self.connected = False

    def stop(self):
        self.enabled = False
        self.revoke()


if __name__ == "__main__":
    p = Pass()
    viewer = ("Ravi", "Phone")
    p.redeem(*viewer)
    print("Mon 10 AM | First connection allowed?", p.connect(*viewer))
    p.advance(6)
    p.power(False)
    print("Mon  4 PM | During outage allowed?", p.connect(*viewer))
    p.advance(8)
    p.power(True)
    print("Mon  6 PM | After reboot allowed?", p.connect(*viewer))
    p.advance(24)
    print("Tue 10 AM | Still connected?", p.connected)
