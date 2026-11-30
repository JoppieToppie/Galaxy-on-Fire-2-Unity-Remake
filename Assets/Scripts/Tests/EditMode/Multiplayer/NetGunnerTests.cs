// NetGunnerTests.cs
// Feature: docs/notes/multiplayer-social.md "Gunner seat" (NetGunner.Refusal, ValidAim): the server gives a gunner seat only
// with a squadmate, both docked at the same station; it keeps it while both are at that station (docked or in its orbit,
// one launching or docking before the other), outside arena matches, the pilot alive with a gun turret and nobody else in
// or on either side of the seat; it passes on only a finite aim of about unit length.
// Expected values: the notes' rules.

using GoF2Remake.Multiplayer;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class NetGunnerTests
    {
        static NetGunner.Seat Refusal(bool mates = true, bool sameStation = true, bool newSeat = true, bool docked = true, bool arena = false,
                                      bool alive = true, bool turret = true, bool taken = false, bool busy = false)
            => NetGunner.Refusal(mates, sameStation, newSeat, docked, arena, alive, turret, taken, busy);

        [Test]
        public void ASquadmateDockedAtTheSameStationTakesTheSeat() => Assert.AreEqual(NetGunner.Seat.Ok, Refusal());

        [Test]
        public void SquadmatesOnly() => Assert.AreEqual(NetGunner.Seat.NotSquad, Refusal(mates: false));

        [Test]
        public void TakenInTheHangarOnly()
        {
            Assert.AreEqual(NetGunner.Seat.NotDocked, Refusal(docked: false));        // in space: not mid flight
            Assert.AreEqual(NetGunner.Seat.NotDocked, Refusal(sameStation: false));
        }

        [Test]
        public void KeptAtThatStationDockedOrInItsOrbit()
        {
            Assert.AreEqual(NetGunner.Seat.Ok, Refusal(newSeat: false, docked: false));   // launched, or one launching first
            Assert.AreEqual(NetGunner.Seat.NotHere, Refusal(newSeat: false, sameStation: false));   // the pilot jumped elsewhere
            Assert.AreEqual(NetGunner.Seat.NotHere, Refusal(newSeat: false, docked: false, alive: false));   // destroyed
            Assert.AreEqual(NetGunner.Seat.NotHere, Refusal(newSeat: false, arena: true));
        }

        [Test]
        public void APilotWithoutAGunTurretTakesNoGunner() => Assert.AreEqual(NetGunner.Seat.NoTurret, Refusal(turret: false));

        [Test]
        public void OneGunnerASeat()
        {
            Assert.AreEqual(NetGunner.Seat.Taken, Refusal(taken: true));   // another player controls that turret
            Assert.AreEqual(NetGunner.Seat.Busy, Refusal(busy: true));     // one of them mans a turret or has a gunner
        }

        [Test]
        public void AimMustBeAFiniteDirection()
        {
            Assert.IsTrue(NetGunner.ValidAim(Vector3.forward));
            Assert.IsTrue(NetGunner.ValidAim(new Vector3(0.6f, 0f, 0.8f)));
            Assert.IsFalse(NetGunner.ValidAim(Vector3.zero));
            Assert.IsFalse(NetGunner.ValidAim(new Vector3(float.NaN, 0f, 1f)));
            Assert.IsFalse(NetGunner.ValidAim(new Vector3(float.PositiveInfinity, 0f, 0f)));
            Assert.IsFalse(NetGunner.ValidAim(Vector3.forward * 1e6f));
        }
    }
}
