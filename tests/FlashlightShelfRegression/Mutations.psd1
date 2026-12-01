@{
    # Each mutation changes one production decision and must fail the row's stated
    # behavior assertion (not compilation or a different row). The scratch runner
    # rejects missing/ambiguous source matches, passing mutants, and wrong failures.
    Mutations = @(
        @{
            Name = 'held-outside-not-replaced'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfRules.cs'
            Find = '!playerHeld && !insideShip'
            Replace = '!insideShip'
            Row = 'held-outside'
            Expect = 'held outside must not respawn'
        }
        @{
            Name = 'inside-away-not-replaced'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfRules.cs'
            Find = '!playerHeld && !insideShip'
            Replace = '!playerHeld && insideShip'
            Row = 'inside-away'
            Expect = 'existing inside item must not be replaced'
        }
        @{
            Name = 'held-item-not-rack-held'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfRules.cs'
            Find = 'return unheld && distanceSquared <= SocketRadius * SocketRadius;'
            Replace = 'return distanceSquared <= SocketRadius * SocketRadius;'
            Row = 'rack-radius'
            Expect = 'held item on socket must survive rack cleanup'
        }
        @{
            Name = 'purchase-initial-supply'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.Items.cs'
            Find = '_freshPurchase || FlashlightShelfConfig.HostRefillEnabled'
            Replace = 'FlashlightShelfConfig.HostRefillEnabled'
            Row = 'fresh-purchase-no-refill'
            Expect = 'shelf must contain four distinct live basics'
        }
        @{
            Name = 'deferred-start-is-not-purchase'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.cs'
            Find = '_freshPurchase = _itemsLoaded && !_startupInProgress;'
            Replace = '_freshPurchase = _itemsLoaded;'
            Row = 'deferred-saved-no-refill'
            Expect = 'saved startup pass after loader must not masquerade as fresh purchase'
        }
        @{
            Name = 'socket-pass-before-shipwide'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.Items.cs'
            Find = 'FindCandidate(i, atSocketOnly: true)'
            Replace = 'FindCandidate(i, atSocketOnly: false)'
            Row = 'socket-first'
            Expect = 'socket candidate must retain its own slot before shipwide adoption'
        }
        @{
            Name = 'shipwide-adopts-purchased-basic'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.Items.cs'
            Find = 'GrabbableObject item = FindCandidate(i, atSocketOnly: false);'
            Replace = 'GrabbableObject item = null;'
            Row = 'adopt-purchased'
            Expect = 'fresh purchase must adopt existing player-bought basic and spawn only three'
        }
        @{
            Name = 'zero-removes-rack-items'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.Items.cs'
            Find = 'if (!_enabled || !IsHost() || !_presentation.IsReady)'
            Replace = 'if (true)'
            Row = 'zero-cleans-only-rack'
            Expect = 'Apply zero must despawn only rack-held unheld basics'
        }
        @{
            Name = 'layout-restores-removed-slots'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.Items.cs'
            Find = '_restore[boundSlot] = true;'
            Replace = '_restore[boundSlot] = false;'
            Row = 'layout-preserves-carried'
            Expect = 'layout bracket must restore only rack-held slot and its battery charge'
        }
        @{
            Name = 'lens-from-local-presence'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = 'bool occupied = false;'
            Replace = 'bool occupied = true;'
            Row = 'client-presence-lights'
            Expect = 'client must light only locally observed occupied socket'
        }
        @{
            Name = 'bind-loaded-stock-before-ready'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.cs'
            Find = 'if (_enabled && IsHost() && _presentation.IsReady)'
            Replace = 'if (false)'
            Row = 'loaded-candidates-before-start'
            Expect = 'post-load binding must preserve saved light carried outside before ship-ready callback'
        }
        @{
            Name = 'capture-saved-origin-before-rack'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = 'if (!IsReady && loadedShipRoot == null)'
            Replace = 'if (!IsReady)'
            Row = 'deferred-offset-refill'
            Expect = 'deferred saved Slot3 must bind to its original socket before item Start'
        }
        @{
            Name = 'dawn-adjusted-mounted-item'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = 'HasSavedPosition = item.scrapPersistedThroughRounds;'
            Replace = 'HasSavedPosition = false;'
            Row = 'saved-offset-rehost'
            Expect = 'adjusted saved Slot0 flashlight must remain mounted after vanilla fall'
        }
        @{
            Name = 'one-frame-startup-settlement'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = 'if (Time.frameCount <= pending.Frame)'
            Replace = 'if (true)'
            Row = 'delayed-fall-pickup-escape'
            Expect = 'one-frame vanilla fall overwrite must restore still-unheld never-held socket item'
        }
        @{
            Name = 'picked-then-dropped-escapes'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = 'item == null || item.hasBeenHeld || !FlashlightShelfEffect.IsUnheld(item)'
            Replace = 'item == null || !FlashlightShelfEffect.IsUnheld(item)'
            Row = 'delayed-fall-pickup-escape'
            Expect = 'picked-then-dropped socket flashlight must not receive late correction'
        }
        @{
            Name = 'displaced-item-escapes'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = '!FlashlightShelfRules.IsRackHeld(true, (item.transform.position - _sockets[pending.Slot].position).sqrMagnitude)'
            Replace = 'false'
            Row = 'delayed-fall-pickup-escape'
            Expect = 'moved-away flashlight must escape pending fall correction'
        }
        @{
            Name = 'unbound-purchases-survive-zero'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.Items.cs'
            Find = 'if (boundSlot < 0)'
            Replace = 'if (boundSlot < 0 && !TryDespawn(item))'
            Row = 'unbound-extras-survive-zero-rebuild'
            Expect = 'rebuild must not consume either unbound purchased flashlight at held slot'
        }
        @{
            Name = 'client-local-parent'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = 'if (item.transform.parent != _parent)'
            Replace = 'if (false)'
            Row = 'client-root-spawn-elevator-parent'
            Expect = 'accepted client socket flashlight must gain local elevator parent and lens'
        }
        @{
            Name = 'pre-snapshot-fall-origin'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfPresentation.cs'
            Find = 'ShipPosition = shipRoot.InverseTransformPoint(item.transform.position);'
            Replace = 'ShipPosition = item.transform.position;'
            Row = 'client-root-spawn-elevator-parent'
            Expect = 'early client Start must rebind world-origin socket after vanilla reparent and snapshot'
        }
        @{
            Name = 'S1-keepforced-off'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.cs'
            Find = 'ClearOwnership(keepRack: stillOwned);'
            Replace = 'ClearOwnership(keepRack: false);'
            Row = 'fired-reset-keeps-a-granted-shelf'
            Expect = '[1904-S1-S1]'
        }
        @{
            Name = 'S1-keepforced-on'
            File = 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/FlashlightShelfEffect.cs'
            Find = 'ClearOwnership(keepRack: stillOwned);'
            Replace = 'ClearOwnership(keepRack: true);'
            Row = 'fired-reset-drops-an-ungranted-shelf'
            Expect = '[1904-S1-S2]'
        }
    )
}
