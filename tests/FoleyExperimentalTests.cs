// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests the encryption of Foley Experimental, with a pack and a key that are made up.

using Xunit;


public class FoleyExperimentalTests {
    [Fact]
    public void OnlyTheKeyOpensThePack() {
        byte[] bytes = [1, 2, 3, 4, 5];
        byte[] pack = FoleyExperimental.Encrypt(bytes, "a key");
        Assert.Equal(bytes, FoleyExperimental.Decrypt(pack, "a key"));
        Assert.Null(FoleyExperimental.Decrypt(pack, "another key"));
    }
}
